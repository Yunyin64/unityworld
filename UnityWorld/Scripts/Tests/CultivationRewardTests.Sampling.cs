using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Tests;

internal static partial class CultivationRewardTests
{
    private static void Sampling(CultivationDefine method)
    {
        foreach (var (insight, bonus) in new[] { (4, -3), (7, -2), (8, -1), (9, -1), (10, 0),
                     (11, 1), (12, 1), (13, 2), (15, 2), (16, 3), (20, 4) })
            Check(CultivationMgr.InsightBonus(insight) == bonus &&
                CultivationMgr.PracticePerWeek(insight) == 5 + bonus, $"悟性 {insight} 对应加值 {bonus}");
        Check(CultivationMgr.PracticePerWeek(-11) == 0, "极低悟性不会倒扣进度");
        var cards = CardDefineMgr.Instance.GetAll();
        var point = method.Points[1];
        var matches = point.MatchingCardIds;
        Check(matches.SequenceEqual(["test_draw_a", "test_draw_b", "test_draw_c"]),
            "全部符合的卡自动入选，部分标签、空标签和省略标签的卡均无法命中");

        var npc = NpcMgr.Instance.AssembleGenerated(new NpcDefine { ID = "reward-sampling" }, NpcAssemblySource.Player);
        CultivationMgr.Instance.AddCultivation(npc, method.ID, 0);
        var book = npc.GetAllSlots().Single();
        var seed = new SoulData(12345);
        string[] Sample()
        {
            int before = CardMgr.Instance.Count;
            var result = GongFaSystemReward.DrawCandidates(point.MatchingCardIds, npc.GetAllCards(), seed, 2);
            Check(before == CardMgr.Instance.Count && result.Distinct().Count() == result.Length, "抽样无实例副作用且候选互异");
            return result;
        }

        Check(Sample().Length == 2, "三种未拥有抽两种");
        npc.GainCard(matches[0]);
        Check(Sample().Order().SequenceEqual(matches.Skip(1)), "两种未拥有均优先");
        npc.GainCard(matches[1]);
        Check(Sample()[0] == matches[2], "只缺一种时先保留，再用已拥有补第二张");
        npc.GainCard(matches[2]);
        Check(Sample().Length == 2, "全部已拥有仍抽两种");

        var first = Enumerable.Range(0, 12).Select(i => string.Join(",", Sample())).ToArray();
        seed = new SoulData(12345);
        // 重新执行相同抽样前缀，用持卡快照分别复现前三次拥有数量。
        var held = npc.GetAllCards().Where(c => matches.Contains(c.DefineId)).ToArray();
        for (int n = 0; n <= 3; n++)
            GongFaSystemReward.DrawCandidates(matches, held.Take(n), seed, 2);
        CultivationDefineMgr.Instance.MatchCardRewards(cards.Reverse());
        foreach (string expected in first)
        {
            book.GetRewards();
            Check(string.Join(",", Sample()) == expected, "卡牌定义倒序、重复读取快照不改变种子序列");
        }

        var only = CultivationDefineMgr.Instance.Get("test_reward_second").Points[1].MatchingCardIds;
        Check(GongFaSystemReward.DrawCandidates(only, held, seed, 3).SequenceEqual(["test_draw_a"]), "唯一候选可重复获得");
        Check(GongFaSystemReward.DrawCandidates(matches, held, seed, -1).Length == 1, "低于一张仍留一个候选");
        Check(GongFaSystemReward.DrawCandidates(matches, held, seed, 12).Order().SequenceEqual(matches),
            "抽选超过池子时不重复补位");
        int draw = npc.GetBaseManaDraw();
        npc.Stats.SetBase("WuXing", 9);
        var firstBook = Learn(npc, method.ID, 50);
        var initial = firstBook.GetRewards()!.GetCandidates(1).ToArray();
        npc.Stats.SetBase("WuXing", 11);
        Check(initial.Length == 2 && Learn(npc, method.ID, 50).GetRewards()!.GetCandidates(1).Count == 3,
            "基础三张，悟性加值改变新解锁的候选数，受三张池限制");
        npc.Stats.SetBase("GongFaDrawBase", 0);
        Check(Learn(npc, method.ID, 50).GetRewards()!.GetCandidates(1).Count == 1 &&
            firstBook.GetRewards()!.GetCandidates(1).SequenceEqual(initial) && npc.GetBaseManaDraw() == draw,
            "基础候选数独立于抽灵量，重读旧节点不重抽");
        NpcMgr.Instance.Remove(npc.Id);
        Console.WriteLine("CULTIVATION_REWARD_SAMPLING_OK");
    }
}
