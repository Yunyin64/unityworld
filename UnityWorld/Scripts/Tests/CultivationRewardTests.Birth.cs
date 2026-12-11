using System.Text.Json;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

internal static partial class CultivationRewardTests
{
    private const string WeekMethod = "test_weekly_card_draw";

    internal static void WriteWeekFixture(string data)
    {
        var method = MetalFixture(WeekMethod);
        method.PathType = PracticePath.Ling;
        method.Points[2] = new CultivationPointDefine
        {
            Threshold = 80, Type = CultivationPointType.CardDraw, RequiredTags = ["验收金", "验收攻击"]
        };
        File.WriteAllText(Path.Combine(data, "Practice", "GongFa", "weekly-draw.json"), JsonSerializer.Serialize(new[] { method }, Json));
        // 卡片只在验收数据目录内存在，正式卡的临时 Tag 可以独立调整。
        File.WriteAllText(Path.Combine(data, "Card", "weekly-draw.json"), """
            [
                {"ID":"test_weekly_card_draw","SizeShape":"1","Keywords":["GongFa","Passive"]},
                {"ID":"test_draw_a","SizeShape":"1","Tags":["验收金","验收攻击","验收唯一"]},
                {"ID":"test_draw_b","SizeShape":"1","Tags":["验收金","验收攻击","验收攻击"]},
                {"ID":"test_draw_c","SizeShape":"1","Tags":["验收金","验收攻击"]},
                {"ID":"test_draw_partial","SizeShape":"1","Tags":["验收金"]},
                {"ID":"test_draw_empty","SizeShape":"1","Tags":[]},
                {"ID":"test_draw_omitted","SizeShape":"1"}
            ]
            """);
    }

    private static NpcDefine At(int progress) => new()
    {
        ID = "reward-assembly", MainGongFaId = WeekMethod,
        InitStat = new() { ["ShenShi"] = 12, ["QiXue"] = 10, ["QiGan"] = 20, ["TiPo"] = 10 },
        InitGongFa = [new() { DefineId = WeekMethod, CurrentPoint = progress, PlacementIndex = 1 }],
        InitCardPlacements = [new() { Key = WeekMethod, Value = new(3, 3) }]
    };

    private static string BirthMatrix()
    {
        var manager = NpcMgr.Instance;
        var init = At(60);
        var choices = new List<string>();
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
                Check(start == 1 && granted == 0 && pending == 0 && owner.GetBackpackCardPosition(book.Id) == new BackpackPosition(3, 3),
                    "模板只有显式实例和位置");
            else
                Check(data.GetSelected(0) == "card_jin_slash" && data.GetCandidates(1).Count == 2 &&
                    (source == NpcAssemblySource.Player ? (pending == 1 && granted == 1) :
                    (pending == 0 && granted == 2 && data.GetCandidates(1).Contains(data.GetSelected(1)))),
                    "正式出生按角色来源处理节点");
            Check(owner.TrySetPracticeGongFa(book.Id) && CultivationMgr.Instance.AddProgress(owner, 25) == 25, "60 到 85 点");
            var after = book.GetRewards()!;
            int pendingAfter = after.Nodes.Count(i => after.GetSelected(i) == null);
            Check(after.GetCandidates(2).Count == 2 && owner.GetAllCards().Count - start == (source == NpcAssemblySource.Player ? 0 : 1) &&
                pendingAfter == (source == NpcAssemblySource.Player ? 2 : 0), "三类角色只处理新跨过的 80 点节点");
            choices.Add(string.Join(",", after.Nodes.Select(i => after.GetSelected(i))));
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
        Check(birthBook.GetRewards()!.GetSelected(0) == "card_jin_slash" && birthBook.GetRewards()!.GetCandidates(1).Count == 2 &&
            birthBook.GetRewards()!.GetSelected(1) == null, "Birth 初始玩家 60 点保留真实候选");
        manager.Remove(player.Id);
        player = NewPlayer();
        var singleton = Learn(player, "test_reward_second", 50);
        Check(singleton.GetRewards()!.GetSelected(1) == "test_draw_a" &&
            Learn(player, "test_reward_second", 50).GetRewards()!.GetSelected(1) == "test_draw_a" &&
            player.GetAllCards().Count(c => c.DefineId == "test_draw_a") == 2, "单候选自动发放且已拥有时仍可再得一张");

        var spin = CultivationDefineMgr.Instance.GetAll().First(d => d.DisplayName == "五行轮转功");
        var cycle = Learn(player, spin.ID);
        Check(cycle.GetRewards()!.Nodes.All(i => cycle.GetRewards()!.GetSelected(i) == spin.Points[i].RefId) &&
            cycle.GetRewards()!.Nodes.Count() == spin.Points.Length, "全固定功法每个节点正常授卡");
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
            birth.AssemblySource = NpcAssemblySource.Player;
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
            var ctx = NpcDefineMgr.ToBirthContext(At(45));
            ctx.AssemblySource = source;
            var owner = NpcMgr.Instance.Birth(ctx);
            var book = owner.GetAllSlots().Single(s => s.DefineId == WeekMethod);
            var manager = NpcMgr.Instance;
            Check(owner.TrySetPracticeGongFa(book.Id) && manager.PositionSystem.TryPlace(owner.Id, plane.Id.Value, tile),
                "实际出生的角色可以进入世界周");
            int gain = 85 - book.CurrentPoint;
            int before = owner.GetAllCards().Count;
            int realm = owner.PracticeData.RealmProgress;
            Check(!book.GetRewards()!.Nodes.Contains(1), "45 点尚未解锁 50 点节点");
            owner.Stats.SetBase("WuXing", gain);
            Check(manager.BehaviorSystem.TryStartWork(owner.Id) && WorldMgr.AdvanceWeek().Complete &&
                book.CurrentPoint == 85 && owner.PracticeData.RealmProgress == realm + gain, "实际工作周结算修为及功法进度");
            var rewards = book.GetRewards()!;
            if (source == NpcAssemblySource.Player)
            {
                string[] first = rewards.GetCandidates(1).ToArray();
                string[] last = rewards.GetCandidates(2).ToArray();
                Check(first.Length == 2 && last.Length == 2 && owner.GetAllCards().Count == before, "一周跨两个节点只产生两份待领");
                var alternate = Learn(owner, WeekMethod, 0);
                Check(owner.TrySetPracticeGongFa(alternate.Id) && owner.TrySetPracticeGongFa(book.Id) &&
                    book.GetRewards()!.GetCandidates(1).SequenceEqual(first) && book.TryClaimReward(owner, 1, first[0]) &&
                    !book.TryClaimReward(owner, 1, first[0]) && book.GetRewards()!.GetCandidates(2).SequenceEqual(last) &&
                    book.GetRewards()!.GetSelected(2) == null && owner.GetAllCards().Count == before + 2,
                    "原册两份待领，切换无重抽，含新增功法卡在内持卡增二");
            }
            else
                Check(owner.GetAllCards().Count == before + 2 && new[] { 1, 2 }.All(i => rewards.GetCandidates(i).Contains(rewards.GetSelected(i))),
                    "自动 NPC 同周连过两个节点，每组各领一张");
            manager.Remove(owner.Id);
        }
        Console.WriteLine("CULTIVATION_REWARD_WEEK_OK");
    }
}
