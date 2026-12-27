using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Tests;

public static partial class StoryOptionTests
{
    private static void MixedEffects()
    {
        var npcs = NpcMgr.Instance;
        var mgr = StoryMgr.Instance;
        var player = npcs.Birth(npcs.CreatePlayerBirthContext());
        try
        {
            var book = player.GetAllSlots().Single();
            Check(player.SelectMainGongFa(book.Id).Success, "保存参悟所用主功法");
            int max = CultivationDefineMgr.Instance.Get(book.DefineId).MaxPoint;
            book.CurrentPoint = max - 23;
            int realm = player.PracticeData.RealmProgress;
            player.Stats.AddModifier("JiYuan", StatModifier.Override(10));
            Check(!mgr.TriggerStory("study", player), "缺少特质时 JSON 条件短路，跳过 Lua 判断");
            npcs.TraitSystem.AddTrait(player, "story_mark");
            Check(!mgr.TriggerStory("study", player) && mgr.KarmaCount(player.Id) == 0, "通过 JSON 还需通过 Lua 条件");
            player.Stats.AddModifier("JiYuan", StatModifier.Override(11));
            Check(mgr.TriggerStory("study", player) && mgr.KarmaCount(player.Id) == 1 && player.HasTrait("story_mark"),
                "JSON 先移除本人特质并入池，Lua 读取结果后重新授予");
            var first = mgr.GetPending(player);
            npcs.TraitSystem.RemoveTrait(player, "story_mark");
            Check(!mgr.TryChooseOption(player, first, "read").Accepted && first.Options is [{ Id: "plain" }] &&
                book.CurrentPoint == max - 23, "答复重验 JSON 条件，失败跳过选项 Lua 及奖励");
            Check(mgr.TryChooseOption(player, first, "plain").Accepted, "仍可选择其他选项");
            npcs.TraitSystem.AddTrait(player, "story_mark");
            Check(mgr.TriggerStory("study", player), "同一配置可以再次触发");
            var second = mgr.GetPending(player);
            Check(mgr.TryChooseOption(player, second, "read").Accepted && !player.HasTrait("story_mark") &&
                book.CurrentPoint == max && player.PracticeData.RealmProgress == realm + 23 &&
                !mgr.TryChooseOption(player, second, "read").Accepted, "JSON 先加 20，Lua 再加 10 实增 3，修为同步且只发一次");
        }
        finally { npcs.Remove(player.Id); }
    }

    private static void Execution()
    {
        var npcs = NpcMgr.Instance;
        var mgr = StoryMgr.Instance;
        var a = npcs.Birth(new BirthContext());
        var b = npcs.Birth(new BirthContext());
        a.Stats.AddModifier("JiYuan", StatModifier.Override(11));
        b.Stats.AddModifier("JiYuan", StatModifier.Override(10));
        var events = new List<string>();
        var random = new Rng(71);
        var control = new Rng(71);
        StoryPrompt submitting = null;
        bool? reentered = null;
        var listener = new DelegateEventListener((id, _, payload) =>
        {
            events.Add(id);
            if (id == "test.reenter") reentered = mgr.TryChooseOption(a, submitting, "chain").Accepted;
            if (id == "story.show" && payload is not StoryPrompt) events.Add("bad.payload");
        });
        string[] keys = ["story.show", "test.hidden", "test.grant", "test.special", "test.plain",
            "test.reenter", "test.next", "test.once", "test.beforeError"];
        foreach (var id in keys) EventMgr.Instance.RegisterEvent("story-actions", id, ScopeKey.Global, listener);
        try
        {
            Check(!mgr.TriggerStory("blocked", a) && mgr.GetPending(a) == null, "触发条件不满足时不执行效果");
            Check(mgr.TriggerStory("hidden", a) && !a.HasTrait("story_mark") && mgr.GetPending(a) == null &&
                events.SequenceEqual(["test.hidden"]), "隐形故事按序授予、移除特质，不显示");
            Check(!mgr.TriggerStory("empty", a) && mgr.GetPending(a) == null, "没有合格选项时不挂起空窗");
            mgr.AddToKarmaPool(b.Id, "empty", 1);
            var empty = mgr.TryDrawKarma(b);
            Check(empty.StoryId == "empty" && empty.Issue.Contains("empty") && empty.Issue.Contains("不满足条件") &&
                mgr.GetPending(b) == null, "抽中的故事没有合格选项时保留原因");
            events.Clear();

            Check(mgr.TriggerStory("grant", a, StoryPoolSource.Will, random) && mgr.TriggerStory("grant", b), "同一故事可独立触发");
            var first = mgr.GetPending(a);
            var second = mgr.GetPending(b);
            Check(first.Options.Select(x => x.Id).SequenceEqual(["plain", "chain", "special"]) &&
                second.Options.Select(x => x.Id).SequenceEqual(["plain", "chain"]) &&
                a.HasTrait("story_mark") && b.HasTrait("story_mark") && first.SourcePool == StoryPoolSource.Will,
                "故事先授予特质，机缘 11 可见反向选项，10 不可见");
            Check(mgr.TriggerStory("shared", a) && ReferenceEquals(mgr.GetPending(a), first) &&
                a.PendingStories.Single().DefineId == "shared" && b.PendingStories.Count == 0 &&
                events.SequenceEqual(["test.grant", "story.show", "test.grant", "story.show"]),
                "本人已有待答时新故事排队，不重放、不覆盖，也不影响其他修士");
            Check(!mgr.TryChooseOption(b, first, "plain").Accepted && !mgr.TryChooseOption(b, second, "special").Accepted &&
                !mgr.TryChooseOption(a, first, "absent").Accepted, "跨人、隐藏和不存在的按钮均不可用");

            npcs.TraitSystem.RemoveTrait(a, "story_mark");
            Check(!mgr.TryChooseOption(a, first, "special").Accepted && ReferenceEquals(first, mgr.GetPending(a)) &&
                first.Options.Count == 2 && !events.Contains("test.special") &&
                StoryDefineMgr.Instance.Get("grant").MergedOptionIds.Count == 3, "失效后刷新原遭遇，不污染公共归属");
            Check(mgr.KarmaCount(a.Id) == 1 && random.Range(0, 100000) == control.Range(0, 100000),
                "重判不改池和随机序列");
            Check(mgr.TryChooseOption(a, first, "plain").Accepted && mgr.TryChooseOption(b, second, "plain").Accepted &&
                !mgr.TryChooseOption(a, first, "plain").Accepted && events.Count(id => id == "test.plain") == 2,
                "两人同一选项独立运行，重复点击无效");
            var queued = mgr.GetPending(a);
            Check(queued.StoryId == "shared" && queued.EncounterId != first.EncounterId &&
                queued.Options is [{ Id: "plain" }] && mgr.TryChooseOption(a, queued, "plain").Accepted,
                "排队期间已移除特质，轮到排队的故事才按最新状态筛选选项");

            mgr.TriggerStory("grant", a);
            var third = mgr.GetPending(a);
            Check(!mgr.TryChooseOption(a, first, "plain").Accepted && mgr.TryChooseOption(a, third, "special").Accepted &&
                !a.HasTrait("story_mark") && mgr.KarmaCount(a.Id) == 3 && events.Count(id => id == "test.special") == 1,
                "同名旧按钮无效，选择乙只执行乙的多个动作，StoryId 不被池参数覆盖");
            events.Clear();
            mgr.TriggerStory("grant", a, StoryPoolSource.Will, random);
            submitting = mgr.GetPending(a);
            Check(mgr.TryChooseOption(a, submitting, "chain").Accepted && reentered == false,
                "同步重入不执行同一选项");
            var next = mgr.GetPending(a);
            control.Range(0, 10);
            Check(next.StoryId == "next" && next.EncounterId != submitting.EncounterId && next.SourcePool == StoryPoolSource.Will &&
                ReferenceEquals(next.Subject, a) && events.SequenceEqual(["test.grant", "story.show", "test.reenter", "test.next", "story.show"]) &&
                random.Range(0, 100000) == control.Range(0, 100000), "下一条有新身份，继承原主体、来源和随机序列");
            Check(mgr.TryChooseOption(a, next, "plain").Accepted, "后续遭遇仍可答复");

            mgr.TriggerStory("broken", a);
            var broken = mgr.GetPending(a);
            events.Clear();
            Fails(() => mgr.TryChooseOption(a, broken, "error_choice"), "test.option.failure");
            Check(!mgr.TryChooseOption(a, broken, "error_choice").Accepted && events.SequenceEqual(["test.once", "test.beforeError"]),
                "依次执行 JSON 动作，后续 Lua 异常原样传播，重试不重放已写入的动作");
            mgr.TriggerStory("shared", b);
            var stale = mgr.GetPending(b);
            mgr.TriggerStory("grant", b);
            var data = npcs.StorySystem.GetData(b.Id);
            Check(data.PendingStories.Count == 1, "注销前有一条排队事件");
            npcs.Remove(b.Id);
            Check(!mgr.TryChooseOption(b, stale, "plain").Accepted && mgr.GetPending(b) == null &&
                !npcs.StorySystem.Contains(b.Id) && data.CurrentStory == null && data.PendingStories.Count == 0 &&
                data.KarmaPool.Count == 0 && stale.Scripts.Count == 0, "角色移除清理池、当前及排队故事与脚本");
        }
        finally
        {
            foreach (var id in keys) EventMgr.Instance.RemoveEvent(id, ScopeKey.Global, listener);
            npcs.Remove(a.Id);
            if (npcs.GetById(b.Id) != null) npcs.Remove(b.Id);
        }
    }
}
