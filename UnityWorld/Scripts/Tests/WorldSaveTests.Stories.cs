using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

public static partial class WorldSaveTests
{
    private static Action PrepareStoryQueue()
    {
        var npcs = NpcMgr.Instance;
        var stories = StoryMgr.Instance;
        var actor = npcs.Birth(new BirthContext());
        TrainMgr.Instance.Create(actor);
        actor.Stats.AddModifier("JiYuan", StatModifier.Override(11, "来访检查"));
        Check(stories.TriggerStory("grant", actor) && stories.TriggerStory("visit", actor) &&
            stories.TriggerStory("trial_visit", actor), "甲已执行并待答，乙、丙已通过触发条件");
        var original = stories.GetPending(actor);
        var choices = original.Options.Select(option => option.Id).ToArray();
        long[] queued = actor.PendingStories.Select(item => item.Id).ToArray();
        Check(choices.Contains("special") && queued.Length == 2 && npcs.TraitSystem.RemoveTrait(actor, "story_mark"),
            "入队后移除甲授予的标记，重新检查触发条件会错误丢弃乙");

        var visitor = npcs.Birth(new BirthContext());
        Check(stories.TriggerStory("trial_visit", visitor), "准备需要重新监听的待答故事");
        long listening = visitor.CurrentStory.Id;
        var winner = npcs.Birth(new BirthContext());
        Check(stories.TriggerStory("trial_wolf", winner), "准备战果分支");
        var result = CombatResult.CombatStageResult(CombatEndReason.AllDefeated, CombatTeam.TeamA, 1, []);
        winner.CurrentStory.ReceiveBattleResult(result);
        Check(winner.CurrentStory.DefineId == "trial_won", "战果已交付，当前停在战后故事");
        long afterBattle = winner.CurrentStory.Id;
        long last = stories.LastEncounter;

        return () =>
        {
            var manager = StoryMgr.Instance;
            var restored = NpcMgr.Instance.GetById(actor.Id);
            var prompt = manager.GetPending(restored);
            var bus = EventMgr.Instance;
            var scope = new ScopeKey(Scope.Npc, visitor.Id.ToString());
            var other = NpcMgr.Instance.GetById(visitor.Id);
            var finished = NpcMgr.Instance.GetById(winner.Id);
            Check(prompt != original && prompt.EncounterId == original.EncounterId &&
                prompt.Options.Select(choice => choice.Id).SequenceEqual(choices) &&
                !restored.HasTrait("story_mark") && manager.KarmaCount(restored.Id) == 1 &&
                restored.PendingStories.Select(story => story.Id).SequenceEqual(queued),
                "两轮读档不重放甲的授卡、入池或选项条件，原有队列顺序不变");
            Check(manager.LastEncounter == last && finished.CurrentStory.Id == afterBattle &&
                finished.CurrentStory.DefineId == "trial_won" && finished.CurrentStory.BattleResult == null &&
                !bus.GetListenerKeys("OnBattleVictory", new ScopeKey(Scope.Npc, winner.Id.ToString())).Any(),
                "战后故事不再广播战果或恢复旧战斗监听");
            Check(bus.GetListenerKeys("test.leave", scope).SequenceEqual([$"Story#{listening}"]) &&
                !bus.GetListenerKeys("test.leave", new ScopeKey(Scope.Npc, actor.Id.ToString())).Any(),
                "只有当前故事监听一次，队尾访客不提前监听");
            var events = new List<string>();
            var observer = new DelegateEventListener((key, _, _) => events.Add(key));
            string[] keys = ["test.visit.json", "test.visit.lua", "test.draw", "test.won"];
            foreach (string key in keys) bus.RegisterEvent("存档故事", key, ScopeKey.Global, observer);
            try
            {
                Check(!manager.TryChooseOption(restored, original, "plain").Accepted &&
                    manager.TryChooseOption(restored, prompt, "plain").Accepted &&
                    restored.CurrentStory.Id == queued[0] && events.SequenceEqual(["test.visit.json", "test.visit.lua"]),
                    "旧答复令牌失效，新答复只执行乙一次且不重跑乙的入队条件");
                Check(manager.TryChooseOption(restored, manager.GetPending(restored), "plain").Accepted &&
                    restored.CurrentStory.Id == queued[1], "乙完成才轮到丙");
                bus.TriggerEvent("test.leave", "", (Scope.Npc, scope.Id));
                bus.TriggerEvent("test.leave", "", (Scope.Npc, scope.Id));
                Check(other.CurrentStory == null && !bus.GetListenerKeys("test.leave", scope).Any() &&
                    events.SequenceEqual(["test.visit.json", "test.visit.lua", "test.draw"]) &&
                    manager.LastEncounter == last + 1, "恢复的监听只响应一次，后续遭遇继续原编号");
            }
            finally
            {
                foreach (string key in keys) bus.RemoveEvent(key, ScopeKey.Global, observer);
            }
        };
    }

    private static Action PrepareStoryPools()
    {
        var manager = StoryMgr.Instance;
        var npcs = NpcMgr.Instance;
        var explorer = npcs.Birth(new BirthContext());
        var train = TrainMgr.Instance.Create(explorer, defineId: "opening");
        var card = BehaviorMgr.Instance.GetCards(explorer.Id).Single(item => item.DefineId == "Behavior_explore");
        // 临时世界内让三个时机发出同一条可观察通知。每次都从正式行为槽读取当时的状态。
        var definition = BehaviorCardDataMgr.Instance.Get(card.DefineId);
        var originalRules = (definition.OnStart, definition.OnTimer, definition.OnEnd);
        var phases = new List<(long Week, bool Exploring, int Used)>();
        var observer = new DelegateEventListener((_, _, _) =>
            phases.Add((train.ElapsedWeeks, npcs.BehaviorSystem.IsExploring(explorer.Id), card.UsageCount)));
        var scope = new ScopeKey(Scope.Npc, explorer.Id.ToString());
        EventMgr.Instance.RegisterEvent("培养行为", "test.hidden", scope, observer);
        try
        {
            definition.OnStart = new StoryTriggerRule { StoryIds = ["hidden"] };
            definition.OnTimer = new StoryTimerRule { Delay = 2, Trigger = definition.OnStart };
            definition.OnEnd = definition.OnStart;
            Check(train.Explore(card.Id, train.CurrentDate).StoryId == "tutorial_wolf", "实际抽走狼妖");
            Check(phases.SequenceEqual([(0L, true, 0), (2L, true, 0), (4L, false, 1)]),
                "培养探索只启动一次，第二周触发一次定时故事，正式计次和释放主槽后才触发完成故事");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("test.hidden", scope, observer);
            (definition.OnStart, definition.OnTimer, definition.OnEnd) = originalRules;
        }
        var prompt = manager.GetPending(explorer);
        var result = manager.TryChooseOption(explorer, prompt, "tutorial_wolf_fight");
        Check(result.Accepted && result.Opponent != null, "准备已消耗遭遇的有限池");
        train.CloseCombat(result.Opponent);
        var fresh = npcs.Birth(new BirthContext());
        var untouched = TrainMgr.Instance.Create(fresh, defineId: "opening");
        var visitor = npcs.Birth(new BirthContext());
        var periodic = npcs.Birth(new BirthContext());
        manager.KarmaTriggerInterval = 10;
        manager.Tick(7);
        manager.AddToFatePool(visitor.Id, 9, "shared");
        manager.AddToFatePool(visitor.Id, 9, "trial_visit");
        manager.AddToFatePool(visitor.Id, 9, "shared");
        manager.AddToKarmaPool(periodic.Id, "shared", 3, [new StoryCondition
        {
            TargetType = StoryConditionTargetType.WorldTime, Operator = StoryConditionOperator.GreaterThanOrEqual, Value = "10"
        }]);

        return () =>
        {
            var actors = NpcMgr.Instance;
            var stories = StoryMgr.Instance;
            var original = actors.GetById(explorer.Id);
            var loaded = TrainMgr.Instance.GetById(train.Id);
            var action = BehaviorCardMgr.Instance.GetById(card.Id);
            stories.AddToKarmaPool(original.Id, "tutorial_wolf", 1);
            Check(loaded.Actor == original && loaded.StartDate.ElapsedWeeks == 0 && loaded.ElapsedWeeks == 4 &&
                stories.KarmaCount(original.Id) == 0 && loaded.Explore(card.Id, loaded.CurrentDate).StoryId == null &&
                action.UsageCount == 1 && loaded.ElapsedWeeks == 4 && WorldTime.CurrentDate.ElapsedWeeks == 1,
                "读回空池，已抽狼妖不放回、再次探索不增加耗时和次数");
            Check(TrainMgr.Instance.GetByNpcId(fresh.Id).Id == untouched.Id &&
                actors.GetById(fresh.Id).StoryData.KarmaPool.Count == 1, "未探索的另一轮开局仍有且只有一只狼");
            var scheduled = actors.GetById(visitor.Id);
            var regular = actors.GetById(periodic.Id);
            var entry = regular.StoryData.KarmaPool.Capture().Entries.Single();
            Check(scheduled.CurrentStory == null && scheduled.StoryData.FatePool.Count == 3 &&
                entry.Weight == 3 && entry.Conditions.Single().Value == "10", "读档本身不触发宿命，劫缘保留权重和条件");
            stories.Tick(2);
            Check(scheduled.CurrentStory.DefineId == "shared" &&
                scheduled.PendingStories.Select(story => story.DefineId).SequenceEqual(["trial_visit", "shared"]) &&
                scheduled.StoryData.FatePool.Count == 0 && regular.CurrentStory == null, "同刻宿命按登记顺序各到期一次");
            stories.Tick(1);
            Check(regular.CurrentStory?.DefineId == "shared" && scheduled.PendingStories.Count == 2 &&
                actors.GetById(fresh.Id).CurrentStory == null, "周期从 7 秒续到 10 秒，培养期不自动抽取");
        };
    }
}
