using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Tests;

internal static partial class CultivationRewardTests
{
    private static Npc NewPlayer() => NpcMgr.Instance.AssembleGenerated(
        new NpcDefine { ID = "cultivation-test-player" }, NpcAssemblySource.Player);

    private static GongFa Learn(Npc owner, string id, int points = -1)
    {
        CultivationMgr.Instance.AddCultivation(owner, id, points);
        return owner.GetAllSlots().Last();
    }

    private static void InstanceClaims(CultivationDefine method, string dataDir)
    {
        var owner = NewPlayer();
        var other = NewPlayer();
        var first = Learn(owner, method.ID, 50);
        var second = Learn(owner, method.ID, 50);
        var foreign = Learn(other, method.ID, 50);
        string[] offered = first.GetRewards()!.GetCandidates(1).ToArray();
        var snapshot = first.GetRewards()!;
        var clone = snapshot.Clone();
        snapshot.Candidates[1][0] = "modified-copy";
        clone.Selected[1] = "modified-clone";
        Check(first.GetRewards()!.GetCandidates(1).SequenceEqual(offered) &&
            first.GetRewards()!.GetSelected(1) == null && clone.GetCandidates(1)[0] == offered[0], "实例数据及候选深拷贝");
        int before = owner.GetAllCards().Count;
        Check(!first.TryClaimReward(other, 1, offered[0]) && !foreign.TryClaimReward(owner, 1, offered[0]) &&
            !first.TryClaimReward(owner, 27, offered[0]) && !first.TryClaimReward(owner, 1, "card_jin_armor"),
            "错持有人、错册、错序号和候选外提交均被拒绝");

        // 抽好后令卡定义临时不可用，强制真实授卡入口在创建实例前失败。
        string empty = Path.Combine(dataDir, "empty-cards.json");
        File.WriteAllText(empty, "[]");
        CardDefineMgr.Instance.Load(empty);
        try
        {
            bool failed = false;
            try { first.TryClaimReward(owner, 1, offered[0]); }
            catch (InvalidOperationException) { failed = true; }
            Check(failed && first.GetRewards()!.GetCandidates(1).SequenceEqual(offered) &&
                first.GetRewards()!.GetSelected(1) == null && owner.GetAllCards().Count == before, "失败保留原候选");
        }
        finally { CardDefineMgr.Instance.Load(); }

        Check(first.TryClaimReward(owner, 1, offered[0]) && !first.TryClaimReward(owner, 1, offered[0]) &&
            first.GetRewards()!.GetSelected(1) == offered[0] && owner.GetAllCards().Count == before + 1,
            "重试仅成功一次");
        CultivationMgr.Instance.RemoveCultivation(owner, method.ID);
        Check(first.GetRewards() == null && !first.TryClaimReward(owner, 1, offered[0]) &&
            second.TryClaimReward(owner, 1, second.GetRewards()!.GetCandidates(1)[0]), "移除一册仍可领取另一册");
        var abandoned = Learn(other, method.ID, 50);
        string staleChoice = abandoned.GetRewards()!.GetCandidates(1)[0];
        other.RemoveCard(other.GetAllCards().Single(c => c.Id == abandoned.Id));
        int afterRemoval = other.GetAllCards().Count;
        Check(!abandoned.TryClaimReward(other, 1, staleChoice) && other.GetAllCards().Count == afterRemoval &&
            foreign.TryClaimReward(other, 1, foreign.GetRewards()!.GetCandidates(1)[0]), "删待领册后旧请求失效，另一册仍可领");
        int id = second.Id;
        NpcMgr.Instance.Remove(owner.Id);
        Check(GongFaMgr.Instance.Rewards.GetData(id) == null, "移除角色清理奖励");
        Console.WriteLine("CULTIVATION_REWARD_CLAIMS_OK");
    }

    private static void ProgressAndRetry(CultivationDefine method, string dataDir)
    {
        var original = method.Points;
        var choice = original[1];
        var delayed = new CultivationPointDefine { Threshold = 50, RefId = "test_reward_retry_card" };
        try
        {
            var last = new CultivationPointDefine { Threshold = 80, Type = CultivationPointType.CardDraw, RequiredTags = ["验收金", "验收攻击"] };
            method.Points = [new() { Threshold = 0, RefId = "card_jin_slash" }, original[0], choice,
                new() { Threshold = 50, RefId = "card_jin_armor" }, delayed, choice, last];
            CultivationDefineMgr.Instance.MatchCardRewards(CardDefineMgr.Instance.GetAll());
            var owner = NewPlayer();
            Check(Learn(owner, method.ID, 0).GetRewards()!.Nodes.Count() == 1, "初始零点也结算零阈值");
            var book = Learn(owner, method.ID, 45);
            Check(owner.TrySetPracticeGongFa(book.Id), "按实例开始修炼");
            int before = owner.GetAllCards().Count;
            bool failed = false;
            try { CultivationMgr.Instance.AddProgress(owner, 40); }
            catch (InvalidOperationException ex) when (ex.Message.Contains(delayed.RefId)) { failed = true; }
            Check(failed && book.CurrentPoint == 45 && owner.GetAllCards().Count == before + 1 && book.GetRewards()!.Nodes.Contains(2), "批内失败保留进度与前一项");
            var offer = book.GetRewards()!.GetCandidates(2).ToArray();
            File.WriteAllText(Path.Combine(dataDir, "Card", "retry-card.json"),
                """[{"ID":"test_reward_retry_card","SizeShape":"1","Keywords":["Passive"]}]""");
            CardDefineMgr.Instance.Load();
            Check(CultivationMgr.Instance.AddProgress(owner, 40) == 40 && book.CurrentPoint == 85 &&
                owner.GetAllCards().Count == before + 2 && book.GetRewards()!.Nodes.Count() == 7 &&
                book.GetRewards()!.GetCandidates(2).SequenceEqual(offer), "恢复后继续后续项，保留原候选");
            Check(book.TryClaimReward(owner, 2, offer[0]) && book.GetRewards()!.GetSelected(5) == null &&
                book.GetRewards()!.GetCandidates(6).Count == 2 &&
                CultivationMgr.Instance.AddProgress(owner, 0) == 0, "同阈值互相独立，加零不再结算");
            Check(Learn(owner, method.ID).CurrentPoint == method.MaxPoint &&
                Learn(owner, method.ID, method.MaxPoint).GetRewards()!.Nodes.Count() == 7, "默认与显式满点覆盖全部节点");
        }
        finally { method.Points = original; }
        Console.WriteLine("CULTIVATION_REWARD_PROGRESS_OK");
    }
}
