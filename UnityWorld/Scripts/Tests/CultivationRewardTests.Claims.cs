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

    private static void ModifierClaims(CultivationDefine method)
    {
        var saved = method.Points;
        var path = method.PathType;
        var owner = NewPlayer();
        var other = NpcMgr.Instance.AssembleGenerated(new NpcDefine { ID = "auto-reward-holder" });
        var point = new CultivationPointDefine
        {
            Threshold = 25,
            Type = CultivationPointType.Modifier,
            StatModifiers = [new() { StatId = "ManaDrawCost", Value = 1 }, new() { StatId = "QiXue", Value = 2 }]
        };
        try
        {
            // 隔离灵修道途的抽灵翻倍，直接核对每册提供的 +1。
            method.PathType = PracticePath.None;
            method.Points = [point, new() { Threshold = 30, RefId = "missing_after_modifier" }];
            int initial = owner.GetBaseManaDraw();
            int health = owner.GetQiXue();
            var book = Learn(owner, method.ID, 25);
            var locked = Learn(owner, method.ID, 0);
            var snapshot = book.GetRewards()!.Clone();
            snapshot.Modifiers[0][0].Value = 100;
            snapshot.Modifiers.Clear();
            int held = owner.GetAllCards().Count;
            Check(book.GetRewards()!.IsPending(0) && book.GetStatModifiers().Count == 0 && !locked.TryClaimModifier(owner, 0) &&
                !book.TryClaimReward(owner, 0, "card_jin_slash") && !book.TryClaimModifier(other, 0) &&
                owner.GetBaseManaDraw() == initial && owner.GetQiXue() == health, "属性待领，副本、错册、错类型与错持有人不影响原记录");
            point.StatModifiers[1].StatId = "missing_stat";
            Check(!book.TryClaimModifier(owner, 0) && book.GetRewards()!.IsPending(0) &&
                owner.GetBaseManaDraw() == initial, "后项无效时前项也不发放，整组保留待领");
            point.StatModifiers[1].StatId = "QiXue";
            point.StatModifiers[1].Value = 3;
            Check(!book.TryClaimModifier(owner, 0) && book.GetRewards()!.IsPending(0), "解锁后不能换成另一组属性领取");
            point.StatModifiers[1].Value = 2;
            Check(book.TryClaimModifier(owner, 0) && !book.TryClaimModifier(owner, 0) &&
                book.GetStatModifiers().SequenceEqual(point.StatModifiers) && locked.GetStatModifiers().Count == 0 &&
                owner.GetBaseManaDraw() == initial && owner.GetQiXue() == health &&
                owner.GetAllCards().Count == held && book.GetRewards()!.GetSelected(0) == $"gongfa:{book.Id}:0" &&
                book.GetRewards()!.GetGrantedCardId(0) == null, "整组加成只领到本册，未装备不改变角色属性");
            Check(owner.SelectMainGongFa(locked.Id).Success && CultivationMgr.Instance.AddProgress(owner, 25) == 25 &&
                locked.TryClaimModifier(owner, 0) && owner.GetBaseManaDraw() == initial + 1 && owner.GetQiXue() == health + 2,
                "已装备的同名主功法领到加成立即生效");
            Check(owner.PlaceBackpackCard(book.Id, 1, 1).Success &&
                owner.GetBaseManaDraw() == initial + 2 && owner.GetQiXue() == health + 4, "主副功法按册叠加");
            Check(!owner.AssignToReserve(book.Id).Success && !owner.GetReserveIds().Contains(book.Id) &&
                owner.GetBackpackCardPosition(book.Id) == new BackpackPosition(1, 1) &&
                owner.GetBaseManaDraw() == initial + 2 && owner.GetQiXue() == health + 4, "战前拒绝把副功法放入备战区，原装备和加成不变");
            var stage = new PracticeStage();
            try
            {
                Check(stage.Init(12345, owner, 20).Success, "用已装备的两册功法进入运转");
                stage.PreStart();
                stage.Start();
                var actor = stage.GetParticipants()[owner.Id];
                var sub = actor.GetField().Single(card => card.Id == book.Id);
                Check(actor.TryRecall(sub) && actor.GetReserve().Contains(sub) &&
                    actor.GetBaseManaDraw() == initial + 2 && actor.GetQiXue() == health + 4, "局内召回副功法保留开场修炼加成");
                Check(actor.TryDeploy(sub, new BackpackPosition(1, 1)) &&
                    actor.GetBaseManaDraw() == initial + 2 && actor.GetQiXue() == health + 4, "重新部署副功法不重复增加属性");
            }
            finally { stage.Cleanup(); }
            Check(owner.UnassignCard(book.Id).Success && book.GetStatModifiers().SequenceEqual(point.StatModifiers) &&
                owner.GetBaseManaDraw() == initial + 1 && owner.GetQiXue() == health + 2, "战前卸回卡库才撤销角色加成，保留卡上加成");
            Check(owner.PlaceBackpackCard(book.Id, 1, 1).Success && !book.TryClaimModifier(owner, 0) &&
                owner.GetBaseManaDraw() == initial + 2 && owner.GetQiXue() == health + 4, "重新装备恢复加成，不重复领取");
            owner.RemoveCard(owner.GetAllCards().Single(c => c.Id == book.Id));
            Check(owner.GetBaseManaDraw() == initial + 1 && owner.GetQiXue() == health + 2 &&
                !book.TryClaimModifier(owner, 0), "失去副功法只撤销该册加成");
            owner.RemoveCard(owner.GetAllCards().Single(c => c.Id == locked.Id));
            Check(owner.GetBaseManaDraw() == initial && owner.GetQiXue() == health, "失去主功法恢复初始属性");

            int previous = other.GetBaseManaDraw();
            int previousHealth = other.GetQiXue();
            int count = other.GetAllCards().Count;
            bool failed = false;
            try { Learn(other, method.ID, 30); }
            catch (InvalidOperationException e) when (e.Message.Contains("missing_after_modifier")) { failed = true; }
            Check(failed && other.GetBaseManaDraw() == previous && other.GetQiXue() == previousHealth && other.GetAllCards().Count == count &&
                other.GetAllSlots().Count == 0, "授法途中发卡失败，撤回这一册的属性和卡牌");
        }
        finally
        {
            method.Points = saved;
            method.PathType = path;
            NpcMgr.Instance.Remove(owner.Id);
            NpcMgr.Instance.Remove(other.Id);
        }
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
        owner.Stats.SetBase("WuXing", 7);
        Check(offered.Length == 3 && Learn(owner, method.ID, 50).GetRewards()!.GetCandidates(1).Count == 1 &&
            first.GetRewards()!.GetCandidates(1).SequenceEqual(offered), "悟性只影响此后解锁的节点");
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
            Check(owner.SelectMainGongFa(book.Id).Success, "正式装备目标功法实例");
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
            Check(generated.SelectMainGongFa(generatedBook.Id).Success, "自动 NPC 装上主功法");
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
                book.GetRewards()!.GetCandidates(6).Count == 3 &&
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
