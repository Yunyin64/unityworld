using UnityWorld.Core;
using UnityWorld.Game.Domain;

namespace UnityWorld.Tests;

public static partial class StoryOptionTests
{
    private static void StoryQueue()
    {
        var npcs = NpcMgr.Instance;
        var mgr = StoryMgr.Instance;
        var actor = npcs.Birth(new BirthContext());
        actor.Stats.AddModifier("JiYuan", StatModifier.Override(11));
        var explorer = npcs.Birth(npcs.CreatePlayerBirthContext());
        var data = npcs.StorySystem.GetData(actor.Id);
        var effects = new List<string>();
        var shown = new List<long>();
        var listener = new DelegateEventListener((key, _, payload) =>
        {
            if (key != "story.show") effects.Add(key);
            if (payload is StoryPrompt prompt && prompt.Subject == actor) shown.Add(prompt.EncounterId);
        });
        string[] keys = ["test.visit.json", "test.visit.lua", "story.show"];
        foreach (var key in keys) EventMgr.Instance.RegisterEvent("visits", key, ScopeKey.Global, listener);
        try
        {
            var train = TrainMgr.Instance.Create(actor);
            npcs.TraitSystem.AddTrait(actor, "story_mark");
            for (int i = 0; i < 3; i++) mgr.AddToFatePool(actor.Id, 0, "visit");
            var copy = data.Clone();
            mgr.Tick(0);
            var first = mgr.GetPending(actor);
            var waiting = actor.PendingStories.ToArray();
            Check(copy.FatePool.Count == 3 && data.FatePool.Count == 0 &&
                effects.SequenceEqual(["test.visit.json", "test.visit.lua"]) &&
                shown.SequenceEqual([first.EncounterId]) && actor.CurrentStory.Id == first.EncounterId &&
                waiting.Length == 2 && waiting.All(story => story.DefineId == "visit") &&
                first.EncounterId < waiting[0].Id && waiting[0].Id < waiting[1].Id,
                "培养中三次同名来访同时到期，各自有实例，只有第一位执行动作和展示");
            var snapshot = data.Clone();
            Check(mgr.TryChooseOption(actor, first, "marked").Accepted && !actor.HasTrait("story_mark"),
                "处理甲后失去来访所需特质");
            var second = mgr.GetPending(actor);
            Check(actor.CurrentStory == waiting[0] && second.Options is [{ Id: "plain" }] &&
                actor.PendingStories.Single() == waiting[1] && effects.Count == 4 && snapshot.PendingStories.Count == 2 &&
                !mgr.TriggerStory("visit", actor) && !mgr.TryChooseOption(actor, first, "plain").Accepted,
                "乙已经发生，不重判事件条件。按钮按最新状态筛选，新的来访仍要判断条件");
            Check(mgr.TryChooseOption(actor, second, "plain").Accepted && actor.CurrentStory == waiting[1] &&
                actor.PendingStories.Count == 0 &&
                effects.SequenceEqual(Enumerable.Repeat(new[] { "test.visit.json", "test.visit.lua" }, 3).SelectMany(pair => pair)) &&
                shown.SequenceEqual([first.EncounterId, waiting[0].Id, waiting[1].Id]), "按甲乙丙顺序各展示一次");
            Check(mgr.TryChooseOption(actor, mgr.GetPending(actor), "plain").Accepted &&
                actor.CurrentStory == null && train.ElapsedWeeks == 0, "三次来访全部处理完毕，不额外推进培养");

            Check(mgr.TriggerStory("nested", actor) && actor.CurrentStory.DefineId == "nested" &&
                actor.PendingStories.Single().DefineId == "shared", "故事动作内触发的新故事只能排队");
            Check(mgr.TriggerStory("empty", actor) && mgr.TriggerStory("grant", actor) &&
                data.KarmaPool.Count == 0 && !actor.HasTrait("story_mark"), "排队期间不提前执行其他故事的动作");
            Check(mgr.TryChooseOption(actor, mgr.GetPending(actor), "plain").Accepted &&
                actor.CurrentStory.DefineId == "shared", "嵌套触发也遵循先后顺序");
            var answer = mgr.TryChooseOption(actor, mgr.GetPending(actor), "plain");
            Check(answer.Accepted && answer.Issue.Contains("empty") && actor.CurrentStory.DefineId == "grant" &&
                actor.HasTrait("story_mark") && data.KarmaPool.Count == 1, "空选项报告原因并继续处理下一位");
            Check(mgr.TriggerStory("only_marked", actor) && mgr.TriggerStory("shared", actor) &&
                mgr.TryChooseOption(actor, mgr.GetPending(actor), "chain").Accepted &&
                actor.CurrentStory.DefineId == "only_marked" &&
                actor.PendingStories.Select(s => s.DefineId).SequenceEqual(["shared", "next"]),
                "答复触发的故事不插队");
            var expired = mgr.GetPending(actor);
            npcs.TraitSystem.RemoveTrait(actor, "story_mark");
            Check(!mgr.TryChooseOption(actor, expired, "marked").Accepted &&
                actor.CurrentStory.DefineId == "shared" && expired.Scripts.Count == 0,
                "当前故事的最后一个选项失效时释放原故事，下一位仍可答复");
            Check(mgr.TryChooseOption(actor, mgr.GetPending(actor), "plain").Accepted &&
                actor.CurrentStory.DefineId == "next" &&
                mgr.TryChooseOption(actor, mgr.GetPending(actor), "plain").Accepted && actor.CurrentStory == null,
                "最后处理选项触发的事件并清空队列");
            TrainMgr.Instance.Finish(train.Id);

            // 先前的来访给 actor 追加了普通劫缘。单独用一位只持有狼妖首遇的修士验收退出。
            var opening = TrainMgr.Instance.Create(explorer, defineId: "opening");
            var card = BehaviorMgr.Instance.GetCards(explorer.Id).Single(c => c.DefineId == "Behavior_explore");
            Check(opening.Explore(card.Id, opening.CurrentDate).StoryId == "tutorial_wolf" &&
                mgr.TriggerStory("shared", explorer), "主动探索后出现一件独立的待办");
            var wolf = mgr.GetPending(explorer);
            TrainMgr.Instance.Finish(opening.Id);
            Check(wolf.Scripts.Count == 0 && explorer.CurrentStory.DefineId == "shared" &&
                !mgr.TryChooseOption(explorer, wolf, "tutorial_wolf_fight").Accepted, "退出培养只撤销探索事件，保留个人来访");
        }
        finally
        {
            foreach (var key in keys) EventMgr.Instance.RemoveEvent(key, ScopeKey.Global, listener);
            npcs.Remove(actor.Id);
            npcs.Remove(explorer.Id);
        }
    }
}
