using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain.Combat
{
    /// <summary>
    /// 单个参战者的战斗结算数据（用于回写大世界）
    /// </summary>
    public class CombatantResult
    {
        /// <summary>对应的大世界 NpcId</summary>
        public int NpcId { get; set; }

        /// <summary>所属阵营</summary>
        public CombatTeam Team { get; set; }

        /// <summary>战斗结束时的状态</summary>
        public CombatantStatus FinalStatus { get; set; }

        /// <summary>预留的本场 HP 总损耗，当前结算未填入</summary>
        public float HpLost { get; set; }

        /// <summary>是否在本场战斗中被击败</summary>
        public bool IsDefeated => FinalStatus == CombatantStatus.Defeated;

        /// <summary>本场战斗内共行动的回合数</summary>
        public int TurnsActed { get; set; }

        /// <summary>本场新增的常驻伤势。卡号属于局内副本，回放与战后提示按定义读取。</summary>
        public IReadOnlyList<StageWoundResult> GainedWounds { get; init; } = [];

        /// <summary>参战消耗卡的次数结算，含已离场卡。</summary>
        public IReadOnlyList<StageConsumptionResult> Consumption { get; init; } = Array.Empty<StageConsumptionResult>();
    }

    /// <summary>
    /// 战斗系统统一结果工厂。
    /// 继承 ContextBase，所有战斗结算数据通过 Set/Get 键值对传递。
    /// </summary>
    public class CombatResult : ContextBase
    {
        /// <summary>本场正式结果是否已提交</summary>
        private bool committed;

        /// <summary>先核对所有参战者，再提交消耗次数和普通伤口。</summary>
        internal string CommitToWorld(IReadOnlyList<(Npc npc, CombatTeam team)> participants, Func<int, int> randomIndex)
        {
            if (committed) return "";
            // 试战仍只返回结果，正式战斗和闭关共用消耗与伤口的提交顺序。
            var outcomes = Get<List<CombatantResult>>("Combatants")
                .Select(result => (participants.Single(item => item.npc.Id == result.NpcId).npc,
                    result.Consumption, result.GainedWounds));
            string issue = StageSettlement.CommitBackpacks(outcomes, randomIndex);
            committed = issue.Length == 0;
            return issue;
        }
        // ── 战斗场景结算 ────────────────────────────────────────

        /// <summary>整场战斗结算结果，供正式战斗回写与试战展示共用</summary>
        public static CombatResult CombatStageResult(
            CombatEndReason endReason,
            CombatTeam winnerTeam,
            int totalTicks,
            List<CombatantResult> combatants)
        {
            var ret = new CombatResult();
            ret.Set("EndReason", endReason);
            ret.Set("WinnerTeam", winnerTeam);
            ret.Set("TotalTicks", totalTicks);
            ret.Set("Combatants", combatants);
            return ret;
        }

        // ── 入槽结果 ───────────────────────────────────────────

        /// <summary>待发槽入槽结果</summary>
        public static CombatResult SlotPushResult(
            bool overflowed,
            ContestData overflowedContestData,
            StageNpc overflowTarget,
            bool triggeredContest,
            (StageNpc attacker, StageNpc target)? contestPair)
        {
            var ret = new CombatResult();
            ret.Set("Overflowed", overflowed);
            ret.Set("OverflowedContestData", overflowedContestData);
            ret.Set("OverflowTarget", overflowTarget);
            ret.Set("TriggeredContest", triggeredContest);
            if (contestPair != null)
                ret.Set("ContestPair", contestPair);
            return ret;
        }

        // ── 对拼结算 ───────────────────────────────────────────

        /// <summary>对拼结算结果</summary>
        public static CombatResult ContestResult(
            StageNpc winner,
            StageNpc loser,
            float damageValue,
            float healValue,
            bool hpZeroed,
            DamageInfo context,
            bool isDraw,
            bool isEmpty)
        {
            var ret = new CombatResult();
            ret.Set("Winner", winner);
            ret.Set("Loser", loser);
            ret.Set("DamageValue", damageValue);
            ret.Set("HealValue", healValue);
            ret.Set("HpZeroed", hpZeroed);
            ret.Set("Context", context);
            ret.Set("IsDraw", isDraw);
            ret.Set("IsEmpty", isEmpty);
            return ret;
        }

        // ── 直击结算 ───────────────────────────────────────────

        /// <summary>直击结算结果</summary>
        public static CombatResult DirectHitResult(
            StageNpc target,
            float damageValue,
            bool hpZeroed,
            DamageInfo context)
        {
            var ret = new CombatResult();
            ret.Set("Target", target);
            ret.Set("DamageValue", damageValue);
            ret.Set("HpZeroed", hpZeroed);
            ret.Set("Context", context);
            return ret;
        }
    }

}
