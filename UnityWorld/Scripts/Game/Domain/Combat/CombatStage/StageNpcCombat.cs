using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    public partial class StageNpc
    {
        // 只提供 C# 和 Lua 的访问入口。战斗状态始终从所属场景取，不在局内角色上保存第二份。
        private CombatStage Battle => Scene as CombatStage
            ?? throw new InvalidOperationException("该角色当前没有参加战斗。");
        private CombatantData BattleData => Battle.GetCombatantData(this);

        /// <summary>读取战斗生命值上限</summary>
        public int GetCombatHpMax() => GetHpMax();
        /// <summary>读取战斗蓝条上限</summary>
        public int GetCombatMpMax() => GetMpMax();
        /// <summary>读取角色可承载的体量上限</summary>
        public int GetCombatSpMax() => GetSpMax();

        /// <summary>战斗所属阵营。其他玩法中的角色没有阵营。</summary>
        public CombatTeam Team
        {
            get => Scene is CombatStage ? BattleData.Team : CombatTeam.None;
            set => BattleData.Team = value;
        }

        /// <summary>当前战斗状态。局内通用逻辑通过 IsActive 查询能否行动。</summary>
        public CombatantStatus Status
        {
            get => Scene is CombatStage ? BattleData.Status : CombatantStatus.Active;
            set => BattleData.Status = value;
        }

        /// <summary>本场战斗的待发拼点，未参战或空槽时没有值。</summary>
        public ContestData PendingSlot
        {
            get => Scene is CombatStage ? BattleData.PendingSlot : null;
            private set => BattleData.PendingSlot = value;
        }

        // 射击和有前招时的后招都等待批末统一处理。
        internal (ContestData Contest, ContestData Previous, StageNpc Target) RowContest
        {
            get => BattleData.RowContest;
            set => BattleData.RowContest = value;
        }

        internal bool HasPendingCombatChanges => BattleData.DamageQueue.Count > 0 || fieldChanges.Count > 0;

        /// <summary>清空目标或切换到同一场战斗的活跃角色。</summary>
        public void ChangeTarget(StageNpc target)
        {
            if (target != null && (!ReferenceEquals(target.Scene, Scene) || !target.IsActive)) return;
            BattleData.Target = target;
            if (target != null) Log($"目标变更：{target.GetName()}");
        }

        /// <summary>在场上体量超限时判负并取消待发，返回本次是否刚刚败退。</summary>
        public bool CheckDefeated()
        {
            if (!IsActive) return false;
            ClampResources();
            int sp = GetSp();
            int spMax = GetSpMax();
            if (sp <= spMax) return false;

            Status = CombatantStatus.Defeated;
            CancelPending("Defeated");
            Log($"当前SP={sp}/{spMax}，状态：{Status}");
            return true;
        }
    }
}
