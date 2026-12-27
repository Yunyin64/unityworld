using UnityWorld.Core;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

public static partial class StoryOptionTests
{
    private static void PoolAndPeriod()
    {
        var npcs = NpcMgr.Instance;
        var mgr = StoryMgr.Instance;
        var trains = TrainMgr.Instance;
        var player = npcs.Birth(npcs.CreatePlayerBirthContext());
        var other = npcs.Birth(new BirthContext());
        var pool = new KarmaPool();
        pool.Add("badEntry", 100, [new StoryCondition { TargetType = StoryConditionTargetType.NpcTrait, FieldName = "story_mark" }]);
        pool.Add("blocked", 100);
        pool.Add("zero", 0);
        pool.Add("one", 1);
        pool.Add("three", 3);
        var random = new Rng(82);
        var control = new Rng(82);
        var origin = new StoryContext(player, StoryPoolSource.Karma, 0, random, "", 1);
        var results = new HashSet<string>();
        for (int i = 0; i < 64; i++)
        {
            var chosen = pool.TryTrigger(random, origin, id => id != "blocked");
            string expected = control.Range(0f, 4f) < 1 ? "one" : "three";
            Check(chosen?.StoryId == expected, "先过滤再按 1:3 抽一次，无二次命中判定");
            results.Add(chosen.StoryId);
        }
        Check(results.Count == 2, "覆盖两段权重区间");

        int hits = 0;
        var listener = new DelegateEventListener((_, _, _) => hits++);
        EventMgr.Instance.RegisterEvent("story-period", "test.hidden", ScopeKey.Global, listener);
        try
        {
            Check(mgr.KarmaCount(other.Id) == 0 && mgr.KarmaCount(player.Id) == 0, "普通出生不自动入池");
            var train = trains.Create(player, new WorldDate(0), "opening");
            mgr.AddToKarmaPool(player.Id, "tutorial_wolf", 3);
            mgr.AddToKarmaPool(other.Id, "blocked", 100);
            mgr.AddToKarmaPool(other.Id, "hidden", 1);
            mgr.AddToFatePool(player.Id, 1, "hidden");
            mgr.Tick(mgr.KarmaTriggerInterval);
            Check(hits == 2 && mgr.GetPending(player) == null && mgr.KarmaCount(player.Id) == 1 &&
                mgr.KarmaCount(other.Id) == 2, "培养期跳过本人周期抽取，宿命和其他人照常触发");
            mgr.Tick(mgr.KarmaTriggerInterval);
            Check(hits == 3 && mgr.GetPending(player) == null, "普通周期劫缘仍然有放回");
            mgr.AddToKarmaPool(player.Id, "hidden", 1);
            trains.Finish(train.Id);
            Check(hits == 3 && mgr.GetPending(player) == null && trains.GetByNpcId(player.Id) == null &&
                mgr.KarmaCount(player.Id) == 1, "退出培养不补抽，仅移除尚未抽过的新手专属事件");
            mgr.Tick(mgr.KarmaTriggerInterval);
            Check(hits == 5 && mgr.GetPending(player) == null, "退出后两人均参与周期检查，保留后来追加的普通劫缘");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("test.hidden", ScopeKey.Global, listener);
            npcs.Remove(player.Id);
            npcs.Remove(other.Id);
        }
    }

    private static void IndependentEncounters()
    {
        var npcs = NpcMgr.Instance;
        var stories = StoryMgr.Instance;
        var trains = TrainMgr.Instance;
        var a = npcs.Birth(new BirthContext());
        var b = npcs.Birth(new BirthContext());
        (Train Train, BehaviorCard Card, Npc Opponent) Prepare(Npc actor)
        {
            var train = trains.Create(actor, defineId: "opening");
            var card = BehaviorMgr.Instance.GiveCard(actor.Id, "Behavior_explore");
            Check(train.StartDate == new WorldDate(0) && train.Explore(card.Id, train.StartDate).StoryId == "tutorial_wolf",
                "开局定义指定起始日和首遇，与修士来源无关");
            var prompt = stories.GetPending(actor);
            var answer = stories.TryChooseOption(actor, prompt, "tutorial_wolf_fight");
            Check(answer.Accepted && answer.Opponent != null, "按修士准备本次遭遇");
            return (train, card, answer.Opponent);
        }

        try
        {
            var first = Prepare(a);
            var second = Prepare(b);
            second.Train.CloseCombat(first.Opponent);
            Check(first.Opponent.Id != second.Opponent.Id && second.Train.StartCombat(first.Opponent).Result == null &&
                ReferenceEquals(first.Train.Opponent, first.Opponent) && ReferenceEquals(second.Train.Opponent, second.Opponent),
                "两个培养有独立对手，不能关闭或接管其他人的战斗");
            trains.Finish(first.Train.Id);
            Check(first.Train.Opponent == null && !npcs.CardSystem.Contains(first.Opponent.Id) &&
                ReferenceEquals(second.Train.Opponent, second.Opponent) && npcs.CardSystem.Contains(second.Opponent.Id) &&
                second.Train.ElapsedWeeks == 4 && second.Card.UsageCount == 1, "结束培养只关闭自己的战前准备");
            npcs.Remove(b.Id);
            Check(second.Train.Opponent == null && !npcs.CardSystem.Contains(second.Opponent.Id) &&
                trains.GetById(second.Train.Id) == null, "注销培养中的修士同时释放自己的临时敌人");
        }
        finally
        {
            npcs.Remove(a.Id);
            if (npcs.GetById(b.Id) != null) npcs.Remove(b.Id);
        }
    }

    private static StoryPrompt BattleHandoff()
    {
        var npcs = NpcMgr.Instance;
        var player = npcs.Birth(npcs.CreatePlayerBirthContext());
        var mgr = StoryMgr.Instance;
        var trains = TrainMgr.Instance;
        var card = BehaviorMgr.Instance.GetCards(player.Id).Single(c => c.DefineId == "Behavior_explore");
        var today = WorldTime.CurrentDate;
        var start = new WorldDate(1);
        var train = trains.Create(player, start, "opening");
        var realReceiver = mgr.BattleReceiver;
        int requests = 0, accepted = 0;
        mgr.BattleReceiver = (current, template) =>
        {
            requests++;
            Check(ReferenceEquals(current, train) && current.NpcId == player.Id && template == "monster_wolf_0",
                "迎战请求交给本人的原培养轮次，使用选项配置的模板");
            if (requests == 1) return (null, "暂未接收");
            var result = realReceiver(current, template);
            if (result.Opponent != null) accepted++;
            return result;
        };

        Check(train.Explore(card.Id, start).StoryId == "tutorial_wolf", "不等周期检查，空丹田首次探索即遇狼");
        var wolf = mgr.GetPending(player);
        Check(wolf.Title == "遭遇狼妖" && wolf.Options is [{ Id: "tutorial_wolf_fight", Text: "迎战" }] &&
            wolf.CardId == card.Id && requests == 0 && mgr.KarmaCount(player.Id) == 0, "展示和读取不替玩家确认");
        var after = start.AfterWeeks(4);
        Check(ReferenceEquals(trains.Create(player, start, "opening"), train) && train.CurrentDate == after &&
            mgr.KarmaCount(player.Id) == 0 && train.Explore(card.Id, after).StoryId == null &&
            ReferenceEquals(mgr.GetPending(player), wolf), "待答期间不能重置日期、补入狼妖或再次探索");
        Check(mgr.TriggerStory("shared", player), "迎战前收到的独立故事进入队列");
        var visit = player.PendingStories.Single();
        var declined = mgr.TryChooseOption(player, wolf, "tutorial_wolf_fight");
        Check(!declined.Accepted && declined.Issue == "暂未接收" && requests == 1 && accepted == 0 &&
            ReferenceEquals(wolf, mgr.GetPending(player)) && player.PendingStories.Single() == visit,
            "明确拒绝保留原选择和队列顺序");
        var result = mgr.TryChooseOption(player, wolf, "tutorial_wolf_fight");
        Check(result.Accepted && result.Opponent != null && npcs.CardSystem.Contains(result.Opponent.Id) &&
            !mgr.TryChooseOption(player, wolf, "tutorial_wolf_fight").Accepted && requests == 2 && accepted == 1 &&
            mgr.GetPending(player) == null && card.UsageCount == 1 && train.CurrentDate == after &&
            WorldTime.CurrentDate == today, "真实接收一次，重复提交不新建对手或再收取时间");
        Check(player.PendingStories.Single() == visit && mgr.TriggerStory("shared", player) &&
            player.PendingStories.Count == 2 && mgr.GetPending(player) == null, "准备期间新来的故事也要排队");
        train.CloseCombat(result.Opponent);
        Check(player.CurrentStory == visit && mgr.TryChooseOption(player, mgr.GetPending(player), "plain").Accepted &&
            mgr.TryChooseOption(player, mgr.GetPending(player), "plain").Accepted && player.CurrentStory == null &&
            card.UsageCount == 1 && train.CurrentDate == after, "准备关闭后继续来访，不重抽也不再扣周");

        mgr.AddToKarmaPool(player.Id, "tutorial_wolf", 1);
        var empty = train.Explore(card.Id, after);
        mgr.AddToKarmaPool(player.Id, "later", 1);
        var waiting = train.Explore(card.Id, after);
        Check(empty.StoryId == null && waiting.StoryId == null && empty.Issue != waiting.Issue && mgr.KarmaCount(player.Id) == 1 &&
            train.CurrentDate == after && card.UsageCount == 1, "已抽事件不重入池，空池与暂不满足条件不扣费");
        npcs.TraitSystem.AddTrait(player, "story_mark");
        Check(train.Explore(card.Id, after).StoryId == "later" && mgr.KarmaCount(player.Id) == 0 &&
            mgr.GetPending(player) == null && card.UsageCount == 2, "动态补入的隐形事件后来满足条件，可以主动抽取");

        // 独立一轮验证无接收方和异常。不能用重试路径掩盖脚本错误。
        trains.Finish(train.Id);
        train = trains.Create(player, start, "opening");
        train.Explore(card.Id, start);
        var retry = mgr.GetPending(player);
        mgr.BattleReceiver = null;
        Check(!mgr.TryChooseOption(player, retry, retry.Options.Single().Id).Accepted &&
            ReferenceEquals(retry, mgr.GetPending(player)), "没有接收方不能算成功");
        mgr.BattleReceiver = (_, _) => throw new InvalidOperationException("test.receiver.failure");
        Fails(() => mgr.TryChooseOption(player, retry, "tutorial_wolf_fight"), "test.receiver.failure");
        Check(mgr.GetPending(player) == null && !mgr.TryChooseOption(player, retry, "tutorial_wolf_fight").Accepted,
            "接收方抛错不重放");
        mgr.BattleReceiver = realReceiver;
        mgr.TriggerStory("shared", player);
        mgr.TriggerStory("visit", player);
        return mgr.GetPending(player);
    }

    private static void FreshWorld(StoryPrompt old)
    {
        var npcs = NpcMgr.Instance;
        var mgr = StoryMgr.Instance;
        // 特意复用旧局编号。仅为这条无动作展示故事登记所需的角色数据。
        var sameId = new Npc(((Npc)old.Subject).Id);
        npcs.BioSystem.Register(sameId, new NpcBioData());
        npcs.HealthSystem.Register(sameId, new NpcHealthData());
        npcs.TraitSystem.Register(sameId, new NpcTraitData());
        npcs.StorySystem.Register(sameId, new NpcStoryData());
        Check(npcs.Add(sameId.Id, sameId), "新世界接入同编号修士");
        mgr.TriggerStory("shared", sameId);
        var fresh = mgr.GetPending(sameId);
        Check(old.Scripts.Count == 0 && sameId.PendingStories.Count == 0 &&
            mgr.GetPending(old.Subject) == null && !mgr.TryChooseOption(sameId, old, "plain").Accepted &&
            mgr.TryChooseOption(sameId, fresh, "plain").Accepted, "重新开局复用编号仍拒绝上局按钮");
        npcs.Remove(sameId.Id);

        var player = npcs.Birth(npcs.CreatePlayerBirthContext());
        TrainMgr.Instance.Create(player, new WorldDate(0), "opening");
        Check(mgr.GetPending(player) == null && mgr.KarmaCount(player.Id) == 1, "新的首位修士重新拥有一次狼妖机会");
    }
}
