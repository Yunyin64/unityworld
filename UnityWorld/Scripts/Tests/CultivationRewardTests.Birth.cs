using System.Text.Json;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

internal static partial class CultivationRewardTests
{
    private const string WeekMethod = "test_weekly_card_draw";
    private const string MixedWeekMethod = "test_weekly_mixed_reward";

    internal static void WriteWeekFixture(string data)
    {
        var method = MetalFixture(WeekMethod);
        method.PathType = PracticePath.Ling;
        method.Points[2] = new CultivationPointDefine
        {
            Threshold = 80, Type = CultivationPointType.CardDraw, RequiredTags = ["验收金", "验收攻击"]
        };
        var mixed = MetalFixture(MixedWeekMethod);
        mixed.PathType = PracticePath.Ling;
        mixed.Points[1] = new CultivationPointDefine { Threshold = 50, RefId = "card_jin_needle" };
        mixed.Points[2] = method.Points[2];
        File.WriteAllText(Path.Combine(data, "Practice", "GongFa", "weekly-draw.json"), JsonSerializer.Serialize(new[] { method, mixed }, Json));
        // 卡片只在验收数据目录内存在，正式卡的临时 Tag 可以独立调整。
        File.WriteAllText(Path.Combine(data, "Card", "weekly-draw.json"), """
            [
                {"ID":"test_weekly_card_draw","SizeShape":"1","Keywords":["GongFa","Passive"]},
                {"ID":"test_weekly_mixed_reward","SizeShape":"1","Keywords":["GongFa","Passive"]},
                {"ID":"test_draw_a","SizeShape":"1","Keywords":["Passive"],"Tags":["验收金","验收攻击","验收唯一"]},
                {"ID":"test_draw_b","SizeShape":"1","Keywords":["Passive"],"Tags":["验收金","验收攻击","验收攻击"]},
                {"ID":"test_draw_c","SizeShape":"1","Keywords":["Passive"],"Tags":["验收金","验收攻击"]},
                {"ID":"test_draw_partial","SizeShape":"1","Keywords":["Passive"],"Tags":["验收金"]},
                {"ID":"test_draw_empty","SizeShape":"1","Keywords":["Passive"],"Tags":[]},
                {"ID":"test_draw_omitted","SizeShape":"1","Keywords":["Passive"]}
            ]
            """);
    }

    private static NpcDefine At(int progress, string methodId = WeekMethod) => new()
    {
        ID = "reward-assembly", MainGongFaId = methodId, InitRealmId = "ling_qi_refining",
        InitStat = new() { ["ShenShi"] = 12, ["QiXue"] = 10, ["QiGan"] = 20, ["TiPo"] = 10, ["WuXing"] = 10 },
        InitGongFa = [new() { DefineId = methodId, CurrentPoint = progress, PlacementIndex = 1 }],
        InitCardPlacements = [new() { Key = methodId, Value = new(3, 3) }]
    };

    private static string BirthMatrix()
    {
        var manager = NpcMgr.Instance;
        var init = At(60);
        var choices = new List<string>();
        // 全局初始牌不属于功法节点奖励，显式计入出生持卡总数。
        int initialCount = GlobalSettingMgr.Instance!.GetList("InitialCardIds").GetArrayLength();
        foreach (var source in new[] { NpcAssemblySource.Player, NpcAssemblySource.Generated, NpcAssemblySource.Template })
        {
            var owner = source == NpcAssemblySource.Template ? manager.Assemble(init) : manager.AssembleGenerated(init, source);
            var book = owner.GetAllSlots().Single(s => s.DefineId == WeekMethod);
            var data = book.GetRewards()!;
            int start = owner.GetAllCards().Count;
            int pending = data.Nodes.Count(i => data.GetSelected(i) == null);
            int granted = data.Nodes.Count() - pending;
            // 只数奖励定义，排除功法本体；账本的已领数必须和真实持有数一致。
            var rewardIds = CultivationDefineMgr.Instance.Get(book.DefineId).Points[1].MatchingCardIds.Append("card_jin_slash").ToHashSet();
            int ownedBefore = owner.GetAllCards().Count(c => rewardIds.Contains(c.DefineId));
            Check(ownedBefore == granted, "初始奖励持卡数与已领记录一致");
            Check(manager.CultivationSystem.GetData(owner.Id).Clone().ChoosesCultivationRewards == (source == NpcAssemblySource.Player),
                "复制持有人保留选择方式");
            if (source == NpcAssemblySource.Template)
                Check(start == initialCount + 1 && granted == 0 && pending == 0 && owner.GetBackpackCardPosition(book.Id) == new BackpackPosition(3, 3),
                    "模板只摆放显式实例，除出生持卡外不自动补发节点卡");
            else
                Check(data.GetCandidates(0).SequenceEqual(["card_jin_slash"]) && data.GetCandidates(1).Count == 3 &&
                    (source == NpcAssemblySource.Player ? (pending == 2 && granted == 0) :
                    (pending == 0 && granted == 2 && data.GetSelected(0) == "card_jin_slash" &&
                        data.GetCandidates(1).Contains(data.GetSelected(1)))),
                    "正式出生按角色来源处理节点");
            Check((owner.GetMainGongFa() == book || owner.SelectMainGongFa(book.Id).Success) &&
                CultivationMgr.Instance.AddProgress(owner, 25) == 25, "装上正式主功法，60 到 85 点");
            var after = book.GetRewards()!;
            int pendingAfter = after.Nodes.Count(i => after.GetSelected(i) == null);
            Check(after.GetCandidates(2).Count == 3 && owner.GetAllCards().Count - start == (source == NpcAssemblySource.Player ? 0 : 1) &&
                pendingAfter == (source == NpcAssemblySource.Player ? 3 : 0), "三类角色只处理新跨过的 80 点节点");
            if (source != NpcAssemblySource.Player)
                choices.Add(string.Join(",", after.Nodes.OrderBy(i => i).Select(i => after.GetSelected(i))));
            int ownedAfter = owner.GetAllCards().Count(c => rewardIds.Contains(c.DefineId));
            int claimedAfter = after.Nodes.Count() - pendingAfter;
            Check(ownedAfter == claimedAfter, "85 点实际持卡和已领奖励相符");
            Console.WriteLine($"REWARD_COUNTS {source} 60点 奖励卡/待领/已领={ownedBefore}/{pending}/{granted} 85点={ownedAfter}/{pendingAfter}/{claimedAfter}");
            manager.Remove(owner.Id);
        }

        var playerBirth = NpcDefineMgr.ToBirthContext(init);
        playerBirth.AssemblySource = NpcAssemblySource.Player;
        var player = manager.Birth(playerBirth);
        var birthBook = player.GetAllSlots().Single(s => s.DefineId == WeekMethod);
        var birthRewards = birthBook.GetRewards()!;
        Check(birthRewards.GetCandidates(0).SequenceEqual(["card_jin_slash"]) && birthRewards.GetCandidates(1).Count == 3 &&
            birthRewards.Nodes.All(i => birthRewards.GetSelected(i) == null) &&
            player.GetAllCards().Count == initialCount + 1, "Birth 初始玩家 60 点留有固定和抽取候选，初始持卡之外只增加功法");
        manager.Remove(player.Id);
        player = NewPlayer();
        var singleton = Learn(player, "test_reward_second", 50);
        Check(singleton.GetRewards()!.GetCandidates(1).SequenceEqual(["test_draw_a"]) &&
            singleton.GetRewards()!.GetSelected(1) == null && player.GetAllCards().Count == initialCount + 1,
            "玩家唯一候选待领，初始持卡之外只增加功法");
        Check(singleton.TryClaimReward(player, 1, "test_draw_a") &&
            player.GetAllCards().Count(c => c.DefineId == "test_draw_a") == 1, "玩家领取第一册唯一候选");
        var secondSingleton = Learn(player, "test_reward_second", 50);
        Check(secondSingleton.GetRewards()!.GetCandidates(1).SequenceEqual(["test_draw_a"]) &&
            secondSingleton.GetRewards()!.GetSelected(1) == null &&
            player.GetAllCards().Count(c => c.DefineId == "test_draw_a") == 1, "已有同名卡时第二册唯一候选仍待领");
        Check(secondSingleton.TryClaimReward(player, 1, "test_draw_a") &&
            !secondSingleton.TryClaimReward(player, 1, "test_draw_a") &&
            player.GetAllCards().Count(c => c.DefineId == "test_draw_a") == 2, "两册各领一次才有两张同名奖励");

        var spin = CultivationDefineMgr.Instance.Get("Ling_ShaRui");
        int beforeCycle = player.GetAllCards().Count;
        var cycle = Learn(player, spin.ID);
        var cycleRewards = cycle.GetRewards()!;
        Check(cycleRewards.Nodes.Count() == spin.Points.Length && cycleRewards.Nodes.All(i =>
            cycleRewards.GetCandidates(i).SequenceEqual([spin.Points[i].RefId]) && cycleRewards.GetSelected(i) == null) &&
            player.GetAllCards().Count == beforeCycle + 1, "修满全固定功法仅获得功法本体，每个节点均待领");
        foreach (int node in cycleRewards.Nodes)
            Check(cycle.TryClaimReward(player, node, spin.Points[node].RefId), "逐个领取全固定功法节点");
        Check(player.GetAllCards().Count == beforeCycle + 1 + spin.Points.Length, "全固定功法每次领取才增加持卡");
        var wheel = CultivationDefineMgr.Instance.Get("Ling_WuXinLunZhuan");
        var threshold = wheel.Points[1].Threshold;
        foreach (var source in new[] { NpcAssemblySource.Generated, NpcAssemblySource.Player, NpcAssemblySource.Template })
        {
            var start = At(threshold, wheel.ID);
            var actor = source == NpcAssemblySource.Template ? manager.Assemble(start) : manager.AssembleGenerated(start, source);
            var wheelBook = actor.GetAllSlots().Single();
            var rewards = wheelBook.GetRewards()!;
            if (source == NpcAssemblySource.Template)
                Check(!rewards.Nodes.Any() && wheelBook.GetStatModifiers().Count == 0, "试战模板不按进度补领属性");
            else if (source == NpcAssemblySource.Player)
                Check(rewards.IsPending(1) && rewards.GetCandidates(1).Count == 0 &&
                    wheelBook.GetStatModifiers().Count == 0, "玩家属性节点只登记待领");
            else
                Check(rewards.GetSelected(1) == $"gongfa:{wheelBook.Id}:1" && rewards.GetGrantedCardId(1) == null &&
                    wheelBook.GetStatModifiers().SequenceEqual(wheel.Points[1].StatModifiers) &&
                    actor.GetBaseManaDraw() == StatDefineMgr.Instance.Get("ManaDrawCost").DefaultValue,
                    "自动 NPC 出生把加成领到功法卡，未装备时不增抽灵，不生成虚拟卡牌");
            manager.Remove(actor.Id);
        }
        var trait = TraitDefineMgr.Instance.Get("brave");
        var originalCards = trait.Cards;
        try
        {
            trait.Cards = [WeekMethod];
            Check(manager.TraitSystem.AddTrait(player, trait.ID), "特质授予功法");
            var fromTrait = player.GetAllSlots().Single(s => s.DefineId == WeekMethod);
            Check(!fromTrait.GetRewards()!.Nodes.Any() && manager.TraitSystem.RemoveTrait(player, trait.ID) &&
                fromTrait.GetRewards() == null, "特质撤销清理实例账本");
        }
        finally { trait.Cards = originalCards; }
        int registered = GongFaMgr.Instance.Count;
        var badTemplate = At(60);
        badTemplate.InitCardPlacements[0].Value = new(4, 4);
        Check(manager.Assemble(badTemplate) == null && GongFaMgr.Instance.Count == registered, "模板装配失败撤销功法登记");
        var broken = CultivationDefineMgr.Instance.Get("test_reward_metal");
        var originalId = broken.Points[2].RefId;
        int cardsBefore = CardMgr.Instance.Count;
        try
        {
            broken.Points[2].RefId = "test_missing_birth_card";
            var birth = NpcDefineMgr.ToBirthContext(init);
            // 自动 NPC 在出生时实际发牌，用它覆盖部分授法后的回滚。
            birth.AssemblySource = NpcAssemblySource.Generated;
            birth.Set("InitGongFa", new List<InitGongFaEntry>
            {
                new() { DefineId = WeekMethod, CurrentPoint = 60 },
                new() { DefineId = broken.ID, CurrentPoint = 85 }
            });
            bool failed = false;
            try { manager.Birth(birth); }
            catch (InvalidOperationException ex) when (ex.Message.Contains(broken.Points[2].RefId)) { failed = true; }
            Check(failed && manager.CultivationSystem.GetCultivation(birth.MainNpc.Id) == null &&
                GongFaMgr.Instance.Count == registered && CardMgr.Instance.Count == cardsBefore, "部分授法后出生失败，角色、已领卡和奖励实例全部释放");
        }
        finally { broken.Points[2].RefId = originalId; }
        manager.Remove(player.Id);
        return string.Join("|", choices);
    }

    internal static void Week(Plane plane, TileId tile)
    {
        foreach (var source in new[] { NpcAssemblySource.Player, NpcAssemblySource.Generated })
        {
            var ctx = NpcDefineMgr.ToBirthContext(At(45, MixedWeekMethod));
            ctx.AssemblySource = source;
            var owner = NpcMgr.Instance.Birth(ctx);
            var book = owner.GetAllSlots().Single(s => s.DefineId == MixedWeekMethod);
            var manager = NpcMgr.Instance;
            Check(owner.SelectMainGongFa(book.Id).Success && manager.PositionSystem.TryPlace(owner.Id, plane.Id.Value, tile),
                "实际出生的角色可以进入世界周");
            const int gain = 40;
            int before = owner.GetAllCards().Count;
            int realm = owner.PracticeData.RealmProgress;
            Check(!book.GetRewards()!.Nodes.Contains(1), "45 点尚未解锁 50 点节点");
            // 夹具保留一周跨两档的意图。加值 +35 恰在距 10 的第 35 个三角数。
            owner.Stats.SetBase("WuXing", 10 + 35 * 36 / 2);
            void WorkOneWeek()
            {
                Check(manager.BehaviorSystem.TryStartWork(owner.Id), "角色接取本周工作");
                var work = manager.BehaviorSystem.GetPrimary(owner.Id);
                WorldMgr.AdvanceWeek();
                Check(work.ElapsedTime == 1 && manager.BehaviorSystem.IsIdle(owner.Id), "世界周只结算一次工作并释放主行为槽");
            }
            WorkOneWeek();
            Check(book.CurrentPoint == 85 && owner.PracticeData.RealmProgress == realm + gain, "实际工作周结算修为及功法进度");
            var rewards = book.GetRewards()!;
            if (source == NpcAssemblySource.Player)
            {
                string[] first = rewards.GetCandidates(1).ToArray();
                string[] last = rewards.GetCandidates(2).ToArray();
                Check(first.SequenceEqual(["card_jin_needle"]) && last.Length == 3 && rewards.Nodes.Count() == 3 &&
                    rewards.Nodes.All(i => rewards.GetSelected(i) == null) && owner.GetAllCards().Count == before,
                    "一周跨 50 点固定与 80 点抽取节点只新增两份待领");
                owner.Stats.SetBase("WuXing", 10);
                WorkOneWeek();
                Check(book.CurrentPoint == 90 && owner.PracticeData.RealmProgress == realm + gain + 5 &&
                    owner.GetAllCards().Count == before && book.GetRewards()!.GetCandidates(2).SequenceEqual(last),
                    "奖励积压时下一周继续增长进度和修为，持卡及候选保持原状");
                Check(book.TryClaimReward(owner, 2, last[1]) && !book.TryClaimReward(owner, 2, last[0]) &&
                    owner.GetAllCards().Count == before + 1 && book.GetRewards()!.GetSelected(1) == null &&
                    book.GetRewards()!.GetSelected(2) == last[1], "先领 80 点，只有选中的候选入包");
                var alternate = Learn(owner, MixedWeekMethod, 0);
                Check(owner.SelectMainGongFa(alternate.Id).Success && owner.SelectMainGongFa(book.Id).Success &&
                    book.GetRewards()!.GetCandidates(1).SequenceEqual(first) && book.TryClaimReward(owner, 1, first[0]) &&
                    !book.TryClaimReward(owner, 1, first[0]) && book.GetRewards()!.GetSelected(1) == first[0] &&
                    book.GetRewards()!.GetSelected(0) == null && owner.GetAllCards().Count == before + 3,
                    "切回后再领 50 点，奖励增量为二，另有一张新功法卡");
            }
            else
                Check(owner.GetAllCards().Count == before + 2 && rewards.GetSelected(1) == "card_jin_needle" &&
                    rewards.GetCandidates(2).Contains(rewards.GetSelected(2)) && rewards.Nodes.All(i => rewards.GetSelected(i) != null),
                    "自动 NPC 同周领到一张固定卡和一张抽取卡，待领数为零");
            manager.Remove(owner.Id);
        }
        MissingWeeklyReward(plane, tile);
        Console.WriteLine("CULTIVATION_REWARD_WEEK_OK");
    }

    // 只改临时夹具的固定奖励，沿自动修炼的真实发卡路径触发结算异常。
    private static void MissingWeeklyReward(Plane plane, TileId tile)
    {
        const string missing = "test_missing_weekly_reward";
        var manager = NpcMgr.Instance;
        var context = NpcDefineMgr.ToBirthContext(At(45, MixedWeekMethod));
        context.AssemblySource = NpcAssemblySource.Generated;
        var owner = manager.Birth(context);
        var book = owner.GetAllSlots().Single(s => s.DefineId == MixedWeekMethod);
        var point = CultivationDefineMgr.Instance.Get(MixedWeekMethod).Points[1];
        var original = point.RefId;
        var previous = WorldMgr.LastWeekResult;
        long before = WorldTime.CurrentDate.ElapsedWeeks;
        int notifications = 0;
        void CountWeek(WorldWeekResult _) => notifications++;
        WorldMgr.WeekCompleted += CountWeek;
        try
        {
            owner.Stats.SetBase("WuXing", 10);
            Check(owner.SelectMainGongFa(book.Id).Success && manager.PositionSystem.TryPlace(owner.Id, plane.Id.Value, tile)
                && manager.BehaviorSystem.TryStartWork(owner.Id), "自动修炼角色已准备跨过 50 点节点");
            point.RefId = missing;
            bool reported = false;
            try { WorldMgr.AdvanceWeek(); }
            catch (InvalidOperationException ex) when (ex.Message.Contains(missing)) { reported = true; }
            Check(reported && book.CurrentPoint == 45 && WorldTime.CurrentDate.ElapsedWeeks == before + 1,
                "缺失奖励卡的原异常传给调用方，日期只变化一次，失败节点不提交进度");
            Check(notifications == 0 && ReferenceEquals(previous, WorldMgr.LastWeekResult),
                "异常周不发布完成通知，也不替换上次完整结果");
        }
        finally
        {
            point.RefId = original;
            WorldMgr.WeekCompleted -= CountWeek;
            manager.Remove(owner.Id);
        }
        var next = WorldMgr.AdvanceWeek();
        Check(manager.GetById(owner.Id) == null && next.Before.ElapsedWeeks == before + 1 && next.After.ElapsedWeeks == before + 2,
            "异常后可以正常移除角色，下一次显式调用从当前日期推进");
    }
}
