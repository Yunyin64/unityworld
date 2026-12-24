namespace UnityWorld.Game.Domain.Combat
{
    public partial class CombatStage
    {
        protected override bool ShouldStopScanning => HasAtMostOneActiveTeam();

        protected override void ResolveBatch(IReadOnlyList<StageNpc> due, IReadOnlyList<StageNpc> endingRounds)
        {
            ResolveBoundaryContests(due);
            ResolveRowContests(due);
            foreach (var npc in endingRounds) npc.ForceOwnPending();
        }

        /// <summary>优先尝试本批的双待发配对。</summary>
        private static void ResolveBoundaryContests(IReadOnlyList<StageNpc> due)
        {
            // 固定候选快照，前一场的回调不能把新待发带进本轮尝试。
            var candidates = due.Select(npc => (Owner: npc, Own: npc.PendingSlot,
                Target: npc.GetTarget(), Other: npc.GetTarget()?.PendingSlot)).ToArray();
            var attempted = new HashSet<(int, int)>();
            foreach (var (owner, own, target, other) in candidates)
            {
                if (target == null || own == null || other == null ||
                    !attempted.Add((Math.Min(owner.Id, target.Id), Math.Max(owner.Id, target.Id)))) continue;
                owner.ProcessContestAtBoundary(own, target, other);
            }
        }

        /// <summary>本批射击先尝试配对，再处理后招入槽。</summary>
        private void ResolveRowContests(IReadOnlyList<StageNpc> due)
        {
            var shots = due.Where(npc => npc.RowContest.Contest?.ContestType == ContestType.SheJi)
                .Select(npc => (Owner: npc, Shot: npc.RowContest.Contest, Target: npc.RowContest.Target,
                    Pending: npc.RowContest.Target?.PendingSlot)).ToArray();
            foreach (var (owner, shot, target, pending) in shots)
            {
                if (target == null || pending == null || !ReferenceEquals(target.PendingSlot, pending) ||
                    !ReferenceEquals(owner.RowContest.Contest, shot) || !TryContestPair(shot, pending) ||
                    !ReferenceEquals(target.PendingSlot, pending) || !ReferenceEquals(owner.RowContest.Contest, shot)) continue;

                owner.RowContest = default;
                owner.ResolveContest(shot, target.TakePending());
            }

            foreach (var (owner, shot, target, _) in shots)
            {
                if (target == null || owner.Id >= target.Id || !ReferenceEquals(owner.RowContest.Contest, shot) ||
                    target.RowContest.Contest is not { ContestType: ContestType.SheJi } other ||
                    !ReferenceEquals(target.RowContest.Target, owner)) continue;
                // 相向的两发箭也是一对候选。射击词取消这次尝试，双方各自入伤。
                TryContestPair(shot, other);
            }

            foreach (var owner in due)
            {
                var (contest, previous, target) = owner.RowContest;
                if (contest == null) continue;
                if (IsFinished || !owner.IsActive)
                {
                    owner.RowContest = default;
                    owner.CancelContestCard(contest, "CombatEnded");
                    continue;
                }

                if (contest.ContestType == ContestType.SheJi)
                {
                    owner.RowContest = default;
                    owner.ResolveUnpairedContest(contest, target);
                    continue;
                }

                if (previous != null && ReferenceEquals(owner.PendingSlot, previous))
                    owner.Straight(owner.TakePending());

                if (!ReferenceEquals(owner.RowContest.Contest, contest)) continue;
                owner.RowContest = default;
                if (IsFinished || !owner.IsActive || owner.PendingSlot != null)
                    owner.CancelContestCard(contest, "PendingUnavailable");
                else
                    owner.AddContestData(contest);
            }
        }

        protected override void FlushChanges() => FlushCombatChanges();

        /// <summary>结算伤害、场上卡变化、批量败退及败退回调产生的后续变化。</summary>
        private void FlushCombatChanges(List<StageNpc>? defeated = null)
        {
            int defeatFollowUpPasses = 0;
            while (true)
            {
                foreach (var npc in OrderedParticipants) npc.DealDamage();
                foreach (var npc in OrderedParticipants) npc.DealFieldChange();
                foreach (var npc in OrderedParticipants)
                    if (npc.CheckDefeated()) (defeated ??= []).Add(npc);

                // 同批角色的败退状态全部确定，监听者才开始响应。回调新增的变化在下一次循环结算。
                if (defeated is { Count: > 0 })
                {
                    foreach (var npc in defeated)
                        TriggerEvent("OnDefeated", new APIContext { Caster = npc });
                    defeated.Clear();
                }
                else if (defeatFollowUpPasses == 0 || !OrderedParticipants.Any(npc => npc.HasPendingCombatChanges))
                {
                    return;
                }

                if (++defeatFollowUpPasses > EventChainBudget)
                    AbortEventChain($"败退回调的后续结算超过诊断预算 {EventChainBudget}");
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
