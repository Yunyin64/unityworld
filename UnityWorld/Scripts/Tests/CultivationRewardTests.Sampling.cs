using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Tests;

internal static partial class CultivationRewardTests
{
    private static void Sampling(CultivationDefine method)
    {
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
            var result = GongFaSystemReward.DrawCandidates(point.MatchingCardIds, npc.GetAllCards(), seed);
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
            GongFaSystemReward.DrawCandidates(matches, held.Take(n), seed);
        CultivationDefineMgr.Instance.MatchCardRewards(cards.Reverse());
        foreach (string expected in first)
        {
            book.GetRewards();
            Check(string.Join(",", Sample()) == expected, "卡牌定义倒序、重复读取快照不改变种子序列");
        }

        var only = CultivationDefineMgr.Instance.Get("test_reward_second").Points[1].MatchingCardIds;
        Check(GongFaSystemReward.DrawCandidates(only, held, seed).SequenceEqual(["test_draw_a"]), "唯一候选可重复获得");
        Console.WriteLine("CULTIVATION_REWARD_SAMPLING_OK");
    }
}
