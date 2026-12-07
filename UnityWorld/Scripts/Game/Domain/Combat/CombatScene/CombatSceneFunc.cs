namespace UnityWorld.Game.Domain.Combat
{
    public partial class CombatScene
    {
        // 同一批里每个到行的角色先各扫一行。充能带来的多余进度留给下一批。
        /// <summary>分批处理达到行扫描进度的活跃角色</summary>
        private void ScanReadyRows()
        {
            var batches = 0;
            while (!IsFinished)
            {
                var due = ActiveCombatants.Where(npc => npc.Backpack.ScanProgress >= TicksPerRow).ToList();
                if (due.Count == 0) return;
                if (++batches > 10000)
                {
                    SetPhaseFinished();
                    throw new InvalidOperationException($"扫描进度循环：Tick={CurrentTick} batches={batches}; " +
                        string.Join("; ", due.Select(npc => $"Npc={npc.Id} progress={npc.Backpack.ScanProgress}")) +
                        "；最近事件/扫描：" + string.Join(" | ", TraceLog.TakeLast(20)));
                }

                foreach (var npc in due)
                {
                    npc.Backpack.TryTakeRow(TicksPerRow);
                    //Trace(npc, $"扫描行 余量={npc.Backpack.ScanProgress}");
                    npc.ScanRow();
                }
                ResolveBoundaryContests(due);
                ResolveRowContests(due);
                FinishScanRows(due);
                AssignTargets();

                // 一方败退即停止后续扫描。若双方仍在场，当前 Tick 的全部扫描批次都应处理。
                if (HasAtMostOneActiveTeam()) CheckEndConditions();
            }
        }

        /// <summary>优先尝试本批的双待发配对。</summary>
        private static void ResolveBoundaryContests(List<CombatNpc> due)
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
        private void ResolveRowContests(List<CombatNpc> due)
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

        /// <summary>处理轮末待发和轮末事件，结算变化后换行</summary>
        private void FinishScanRows(List<CombatNpc> due)
        {
            var endingRounds = due.Where(npc => npc.Backpack.Row == npc.Backpack.Height - 1).ToArray();
            foreach (var npc in endingRounds) npc.ForceOwnPending();
            // 即使没人到轮末，本行产生的伤害和离场也要在换行前结算。
            FlushCombatChanges();

            foreach (var npc in endingRounds)
                if (npc.IsActive) npc.DispatchRoundEvent("OnRoundEnd");
            if (endingRounds.Length > 0) FlushCombatChanges();
            foreach (var npc in endingRounds) npc.ExpireRoundEffects();

            // 轮首监听可跨阵营施加效果。先让同批角色全部换行，再执行新轮回调。
            var startingRounds = new List<CombatNpc>();
            foreach (var npc in due)
            {
                if (!npc.Backpack.FinishRow()) continue;
                Trace(npc, "本方新轮");
                if (npc.IsActive) startingRounds.Add(npc);
            }
            foreach (var npc in startingRounds)
                if (npc.IsActive) npc.BeginBackpackRound();
            FlushCombatChanges();
        }

        /// <summary>结算伤害、场上卡变化、批量败退及败退回调产生的后续变化。</summary>
        private void FlushCombatChanges(List<CombatNpc>? defeated = null)
        {
            int defeatFollowUpPasses = 0;
            while (true)
            {
                foreach (var npc in OrderedCombatants) npc.DealDamage();
                foreach (var npc in OrderedCombatants) npc.DealFieldChange();
                foreach (var npc in OrderedCombatants)
                    if (npc.CheckDefeated()) (defeated ??= []).Add(npc);

                // 同批角色的败退状态全部确定，监听者才开始响应。回调新增的变化在下一次循环结算。
                if (defeated is { Count: > 0 })
                {
                    foreach (var npc in defeated)
                        TriggerCombatEvent("OnDefeated", new APIContext { Caster = npc });
                    defeated.Clear();
                }
                else if (defeatFollowUpPasses == 0 || !OrderedCombatants.Any(npc => npc.HasPendingCombatChanges))
                {
                    return;
                }

                if (++defeatFollowUpPasses > EventChainBudget)
                    AbortEventChain($"败退回调的后续结算超过诊断预算 {EventChainBudget}");
            }
        }

        /// <summary>给缺少有效对手的角色分配首个活跃敌人</summary>
        private void AssignTargets()
        {
            foreach (var npc in ActiveCombatants)
            {
                if (npc.GetTarget()?.IsActive == true) continue;
                npc.ChangeTarget(ActiveCombatants.FirstOrDefault(other => other.Team != npc.Team));
            }
        }
    }
}
