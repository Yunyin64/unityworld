namespace UnityWorld.Game.Domain.Combat
{
    public partial class CombatStage
    {
        protected override bool ShouldStopScanning => HasAtMostOneActiveTeam();

        protected override void ResolveBatch(IReadOnlyList<StageNpc> due, IReadOnlyList<StageNpc> endingRounds)
            => StageNpc.ResolvePending(OrderedParticipants, due, endingRounds);

        protected override void FlushChanges() => FlushCombatChanges();

        /// <summary>结算伤害、场上卡变化、批量败退及败退回调产生的后续变化。</summary>
        private void FlushCombatChanges(List<StageNpc>? defeated = null)
        {
            int followUpPasses = 0;
            while (true)
            {
                // 补灵、掉血或轮末等事件产生的响应也在本次结清，不能等到本方下次扫描。
                StageNpc.ResolvePending(OrderedParticipants);
                foreach (var npc in OrderedParticipants) npc.DealDamage();
                foreach (var npc in OrderedParticipants) npc.DealFieldChange();
                RefreshAuras();
                foreach (var npc in OrderedParticipants)
                    if (npc.CheckDefeated()) (defeated ??= []).Add(npc);

                // 同批角色的败退状态全部确定，监听者才开始响应。回调新增的变化在下一次循环结算。
                if (defeated is { Count: > 0 })
                {
                    foreach (var npc in defeated)
                        TriggerEvent("OnDefeated", new APIContext { Caster = npc });
                    defeated.Clear();
                }
                else if (!OrderedParticipants.Any(npc => npc.HasPendingCombatChanges))
                {
                    return;
                }

                if (++followUpPasses > EventChainBudget)
                    AbortEventChain($"战斗事件的后续结算超过诊断预算 {EventChainBudget}");
            }
        }

        /// <summary>给缺少有效对手的角色分配首个活跃敌人</summary>
        protected override void AssignTargets()
        {
            foreach (var npc in ActiveParticipants)
            {
                if (npc.GetTarget()?.IsActive == true) continue;
                npc.ChangeTarget(ActiveParticipants.FirstOrDefault(other => other.Team != npc.Team));
            }
        }
    }
}
