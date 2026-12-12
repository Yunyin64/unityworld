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
        string fixedCard = method.Points[0].RefId;
        int beforeFixed = owner.GetAllCards().Count;
        Check(!foreign.TryClaimReward(owner, 0, fixedCard) && owner.GetAllCards().Count == beforeFixed,
            "固定卡拒绝其他持有人功法实例的提交");
        Check(first.TryClaimReward(owner, 0, fixedCard) && !first.TryClaimReward(owner, 0, fixedCard) &&
            first.GetRewards()!.GetSelected(0) == fixedCard && second.GetRewards()!.GetSelected(0) == null &&
            owner.GetAllCards().Count == beforeFixed + 1, "固定卡只授予一次，同定义的另一册仍可领取");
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
            Check(CultivationMgr.Instance.AddProgress(owner, 40) == 40 && book.CurrentPoint == 85,
                "缺少待领卡定义时，玩家仍能修到 85 点");
            var pending = book.GetRewards()!;
            Check(owner.GetAllCards().Count == before && pending.Nodes.Count() == 7 &&
                pending.Nodes.All(node => pending.GetSelected(node) == null),
                "玩家过线时只登记节点，即使缺少待领卡定义也能推进");
            var delayedOffer = pending.GetCandidates(4);
            bool failed = false;
            try { book.TryClaimReward(owner, 4, delayed.RefId); }
            catch (InvalidOperationException ex) when (ex.Message.Contains(delayed.RefId)) { failed = true; }
            Check(failed && book.CurrentPoint == 85 && owner.GetAllCards().Count == before &&
                delayedOffer.SequenceEqual([delayed.RefId]) && book.GetRewards()!.GetCandidates(4).SequenceEqual(delayedOffer) &&
                book.GetRewards()!.GetSelected(4) == null, "玩家领取失败保留进度、原候选与待领状态");
            var offer = pending.GetCandidates(2);

            // 自动 NPC 在过线时实际发牌，仍需覆盖同一批次失败后的重试。
            var generated = NpcMgr.Instance.AssembleGenerated(new NpcDefine { ID = "cultivation-test-generated" },
                NpcAssemblySource.Generated);
            var generatedBook = Learn(generated, method.ID, 45);
            Check(generated.TrySetPracticeGongFa(generatedBook.Id), "自动 NPC 开始修炼");
            int generatedBefore = generated.GetAllCards().Count;
            failed = false;
            try { CultivationMgr.Instance.AddProgress(generated, 40); }
            catch (InvalidOperationException ex) when (ex.Message.Contains(delayed.RefId)) { failed = true; }
            var failedBatch = generatedBook.GetRewards()!;
            Check(failed && generatedBook.CurrentPoint == 45 && generated.GetAllCards().Count == generatedBefore + 2 &&
                failedBatch.GetSelected(2) != null && failedBatch.GetSelected(3) == method.Points[3].RefId &&
                failedBatch.GetCandidates(4).SequenceEqual(delayedOffer) && failedBatch.GetSelected(4) == null &&
                !failedBatch.Nodes.Contains(5), "自动 NPC 批次中途失败，保留前两张和待重试节点");

            File.WriteAllText(Path.Combine(dataDir, "Card", "retry-card.json"),
                """[{"ID":"test_reward_retry_card","SizeShape":"1","Keywords":["Passive"]}]""");
            CardDefineMgr.Instance.Load();
            Check(book.TryClaimReward(owner, 4, delayedOffer[0]) && !book.TryClaimReward(owner, 4, delayedOffer[0]) &&
                book.GetRewards()!.GetSelected(4) == delayedOffer[0] && owner.GetAllCards().Count == before + 1,
                "恢复后玩家沿用原候选领取，重复提交不再发卡");
            Check(CultivationMgr.Instance.AddProgress(generated, 40) == 40, "自动 NPC 恢复后可完成原批次");
            var completedBatch = generatedBook.GetRewards()!;
            Check(generatedBook.CurrentPoint == 85 && generated.GetAllCards().Count == generatedBefore + 5 &&
                completedBatch.Nodes.Count() == 7 && completedBatch.Nodes.All(node => completedBatch.GetSelected(node) != null) &&
                completedBatch.GetSelected(2) == failedBatch.GetSelected(2) &&
                completedBatch.GetCandidates(2).SequenceEqual(failedBatch.GetCandidates(2)) &&
                completedBatch.GetSelected(4) == delayedOffer[0], "自动 NPC 继续完成剩余节点，前两张没有重复发放");
            Check(book.TryClaimReward(owner, 2, offer[0]) && book.GetRewards()!.GetSelected(5) == null &&
                book.GetRewards()!.GetCandidates(6).Count == 2 &&
                CultivationMgr.Instance.AddProgress(owner, 0) == 0 && owner.GetAllCards().Count == before + 2,
                "同阈值互相独立，加零不再结算");
            Check(Learn(owner, method.ID).CurrentPoint == method.MaxPoint &&
                Learn(owner, method.ID, method.MaxPoint).GetRewards()!.Nodes.Count() == 7, "默认与显式满点覆盖全部节点");
            NpcMgr.Instance.Remove(generated.Id);
            NpcMgr.Instance.Remove(owner.Id);
        }
        finally { method.Points = original; }
        Console.WriteLine("CULTIVATION_REWARD_PROGRESS_OK");
    }
}
