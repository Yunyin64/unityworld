using UnityWorld.Core;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests;

public static partial class StoryOptionTests
{
    // 测试遭遇复用正式「迎战」，不向正式狼妖数据添加战后剧情。
    private static void WriteBattleTriggers(string folder)
    {
        File.WriteAllText(Path.Combine(folder, "Battle.json"), """
            [
                {
                    "Type": "Story", "ID": "trial_wolf", "IsHide": false,
                    "Title": "试炼", "Text": "与狼妖交手。", "OptionIds": ["tutorial_wolf_fight", "plain"],
                    "Triggers": [
                        { "Event": "OnBattleVictory", "StoryId": "trial_won" },
                        { "Event": "OnBattleDefeat", "StoryId": "trial_lost" },
                        { "Event": "OnBattleDraw", "StoryId": "trial_draw" }
                    ]
                },
                {
                    "Type": "Story", "ID": "trial_won", "IsHide": false,
                    "Title": "战胜", "Text": "狼妖逃入山林。", "OptionIds": ["plain"],
                    "Actions": [{ "Action": "TriggerEvent", "EventName": "test.won" }]
                },
                {
                    "Type": "Story", "ID": "trial_lost", "IsHide": false,
                    "Title": "战败", "Text": "退回山下。", "OptionIds": ["plain"],
                    "Actions": [{ "Action": "TriggerEvent", "EventName": "test.lost" }]
                },
                {
                    "Type": "Story", "ID": "trial_draw",
                    "Actions": [{ "Action": "TriggerEvent", "EventName": "test.draw" }]
                },
                {
                    "Type": "Story", "ID": "trial_visit", "IsHide": false,
                    "Title": "访客", "Text": "有人来访。", "OptionIds": ["plain", "trial_bye"],
                    "Triggers": [
                        { "Event": "test.leave", "StoryId": "trial_draw" },
                        { "Event": "test.blocked", "StoryId": "blocked" }
                    ]
                },
                {
                    "Type": "Option", "ID": "trial_bye", "Text": "送客",
                    "Actions": [{ "Action": "TriggerEvent", "EventName": "test.leave" }]
                }
            ]
            """);
    }

    private static void BattleTriggers()
    {
        var npcs = NpcMgr.Instance;
        var stories = StoryMgr.Instance;
        var actor = npcs.Birth(npcs.CreatePlayerBirthContext());
        var other = npcs.Birth(new BirthContext());
        var train = TrainMgr.Instance.Create(actor);
        var card = BehaviorMgr.Instance.GetCards(actor.Id).Single(c => c.DefineId == "Behavior_explore");
        var scope = new ScopeKey(Scope.Npc, actor.Id.ToString());
        var bus = EventMgr.Instance;
        string[] outcomes = ["OnBattleVictory", "OnBattleDefeat", "OnBattleDraw"];
        string[] actions = ["test.won", "test.lost", "test.draw"];
        var received = new List<(string Id, object Result)>();
        var effects = new List<string>();
        var results = new DelegateEventListener((id, _, value) => received.Add((id, value)));
        var observer = new DelegateEventListener((id, _, _) => effects.Add(id));
        foreach (var name in outcomes) bus.RegisterEvent("test-results", name, scope, results);
        foreach (var name in actions) bus.RegisterEvent("test-effects", name, ScopeKey.Global, observer);
        bool Listening() => outcomes.Any(id => bus.GetListenerKeys(id, scope).Any(key => key.StartsWith("Story#")));

        (Story Story, Npc Opponent) Prepare()
        {
            Check(train.Explore(card.Id, train.CurrentDate).StoryId == "trial_wolf", "从测试劫缘池抽取迎战事件");
            var story = actor.CurrentStory;
            var prompt = stories.GetPending(actor);
            var answer = stories.TryChooseOption(actor, prompt, "tutorial_wolf_fight");
            Check(answer.Accepted && answer.Opponent != null && actor.CurrentStory == story && Listening() &&
                stories.GetPending(actor) == null && prompt.Scripts.Count == 0 &&
                !stories.TryChooseOption(actor, prompt, "tutorial_wolf_fight").Accepted,
                "进入准备只保留发起战斗的故事，不保留旧按钮");
            return (story, answer.Opponent);
        }

        try
        {
            stories.AddToKarmaPool(actor.Id, "trial_wolf", 1);
            var canceled = Prepare();
            Check(train.StartCombat(canceled.Opponent).Result == null && actor.CurrentStory == canceled.Story &&
                received.Count == 0 && Listening(), "空丹田校验失败，原故事和对手保留，不发布战果");
            train.CloseCombat(canceled.Opponent);
            Check(actor.CurrentStory == null && !Listening() && received.Count == 0 && effects.Count == 0,
                "取消整备释放故事，不触发胜败分支");

            Check(actor.SelectMainGongFa(actor.GetAllSlots().Single().Id).Success, "试炼保存主功法");
            CombatResult previous = null;
            foreach (var (winner, signal, next, action) in new[]
            {
                (CombatTeam.TeamA, "OnBattleVictory", "trial_won", "test.won"),
                (CombatTeam.TeamB, "OnBattleDefeat", "trial_lost", "test.lost"),
                (CombatTeam.None, "OnBattleDraw", "trial_draw", "test.draw")
            })
            {
                var (story, opponent) = Prepare();
                var date = train.CurrentDate;
                int uses = card.UsageCount;
                if (previous != null)
                {
                    bus.TriggerEvent("OnBattleVictory", previous, (Scope.Npc, scope.Id));
                    Check(actor.CurrentStory == story && actor.PendingStories.Count == 0 && effects.Count == 0,
                        "同一修士上一场的通知不能决定本场分支");
                }
                received.Clear();
                for (int i = 0; i < 3; i++) stories.TriggerStory("trial_visit", actor);
                var visits = actor.PendingStories.ToArray();
                Check(visits.Length == 3 && !bus.GetListenerKeys("test.leave", scope).Any(), "队尾访客不提前监听");
                // 只固定双方的开场状态，胜负、结算与通知都经过正式战斗入口。
                var run = train.StartCombat(opponent, stage =>
                {
                    if (stage.CurrentTick != 0) return;
                    foreach (var npc in stage.GetCombatants().Values)
                        if (npc.Team != winner) npc.Status = CombatantStatus.Defeated;
                });
                Check(run.Result?.GetValue<CombatTeam>("WinnerTeam") == winner && story.BattleResult == run.Result &&
                    received.Count == 1 && received[0].Id == signal && ReferenceEquals(received[0].Result, run.Result) &&
                    !Listening() && effects.Count == 0, "原故事收到唯一正式战果，解除监听且不提前执行后续");
                var tail = actor.PendingStories.Last();
                Check(actor.CurrentStory == visits[0] && actor.PendingStories.SequenceEqual([visits[1], visits[2], tail]) &&
                    tail.DefineId == next && tail.Id != story.Id && tail.SourcePool == story.SourcePool,
                    "胜、负、平分别触发对应故事，排在所有来访之后");
                Check(train.StartCombat(opponent).Result == null && received.Count == 1, "重复开战没有第二份通知");
                foreach (var visit in visits)
                {
                    Check(actor.CurrentStory == visit && effects.Count == 0 &&
                        stories.TryChooseOption(actor, stories.GetPending(actor), "plain").Accepted,
                        "原队列不被战果打断，逐个处理来访");
                }
                Check(effects.SequenceEqual([action]) && train.CurrentDate == date && card.UsageCount == uses,
                    "轮到战后故事才执行一次，不重抽、不扣周也不重复用卡");
                if (winner != CombatTeam.None)
                    Check(actor.CurrentStory == tail && stories.TryChooseOption(actor, stories.GetPending(actor), "plain").Accepted,
                        "显示分支可独立答复");
                Check(actor.CurrentStory == null && actor.PendingStories.Count == 0, "隐形分支也按队列执行，完成后不挂空窗");
                previous = run.Result;
                effects.Clear();
            }

            stories.TriggerStory("trial_visit", actor);
            bus.TriggerEvent("test.leave", "", (Scope.Npc, other.Id.ToString()));
            Check(effects.Count == 0 && actor.CurrentStory.DefineId == "trial_visit", "别人的通知不能触发本人的故事");
            bus.TriggerEvent("test.leave", "", (Scope.Npc, scope.Id));
            bus.TriggerEvent("test.leave", "", (Scope.Npc, scope.Id));
            Check(effects.SequenceEqual(["test.draw"]) && actor.CurrentStory == null &&
                !bus.GetListenerKeys("test.leave", scope).Any(), "普通本人通知也能使用 Triggers，只响应一次");
            stories.TriggerStory("trial_visit", actor);
            Check(stories.TryChooseOption(actor, stories.GetPending(actor), "trial_bye").Accepted &&
                effects.SequenceEqual(["test.draw", "test.draw"]) && actor.CurrentStory == null,
                "选项的 JSON 通知在本次动作完成后才触发后续，不重入答复");
            stories.TriggerStory("trial_visit", actor);
            bus.TriggerEvent("test.blocked", "", (Scope.Npc, scope.Id));
            Check(actor.CurrentStory == null && actor.PendingStories.Count == 0,
                "后续的触发条件不满足时不入队，原故事也不会悬挂");
            Prepare();
            TrainMgr.Instance.Finish(train.Id);
            Check(actor.CurrentStory == null && !Listening(), "结束培养卸下仍在等待战果的故事监听");
            stories.TriggerStory("trial_wolf", other);
            var otherScope = new ScopeKey(Scope.Npc, other.Id.ToString());
            Check(bus.GetListenerKeys("OnBattleVictory", otherScope).Any(), "当前故事已登记监听");
            npcs.Remove(other.Id);
            Check(!bus.GetListenerKeys("OnBattleVictory", otherScope).Any(), "注销修士时释放尚未答复的故事监听");
        }
        finally
        {
            foreach (var name in outcomes) bus.RemoveEvent(name, scope, results);
            foreach (var name in actions) bus.RemoveEvent(name, ScopeKey.Global, observer);
            npcs.Remove(actor.Id);
            if (npcs.GetById(other.Id) != null) npcs.Remove(other.Id);
        }
    }
}
