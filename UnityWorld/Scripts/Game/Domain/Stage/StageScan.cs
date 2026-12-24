namespace UnityWorld.Game.Domain
{
    public abstract partial class Stage
    {
        /// <summary>同一时刻到期的角色各扫一批，统一结算后才消费额外充能。</summary>
        private void ScanReadyBatches()
        {
            var batches = 0;
            while (!IsFinished)
            {
                var due = ActiveParticipants.Where(npc => npc.Backpack.ScanProgress >= TicksPerRow).ToList();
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
                    npc.Backpack.ScanBatch();
                }
                var endingRounds = due.Where(npc => npc.Backpack.BatchIndex + 1 == npc.Backpack.BatchCount).ToArray();
                ResolveBatch(due, endingRounds);
                FinishBatch(due, endingRounds);
                AssignTargets();

                // 时长上限只在 Tick 结束时检查。玩法若已提前结束，不能再消费剩余充能。
                if (ShouldStopScanning) CheckEndConditions();
            }
        }

        /// <summary>同刻到期的背包均已扫描完毕。交互发生在轮末事件和换轮之前。</summary>
        protected virtual void ResolveBatch(IReadOnlyList<StageNpc> due, IReadOnlyList<StageNpc> endingRounds) { }

        /// <summary>某些玩法可在同一个 Tick 的两批之间提前结束。</summary>
        protected virtual bool ShouldStopScanning => false;

        private void FinishBatch(IReadOnlyList<StageNpc> due, IReadOnlyList<StageNpc> endingRounds)
        {
            // 即使没人换轮，也必须在下一批扫描前处理本批产生的入场、离场与资源变化。
            FlushChanges();

            foreach (var npc in endingRounds)
                if (npc.IsActive) npc.DispatchRoundEvent("OnRoundEnd");
            if (endingRounds.Count > 0) FlushChanges();
            foreach (var npc in endingRounds) npc.ExpireRoundEffects();

            // 轮首监听可影响其他背包。先推进所有到期角色，再执行新轮回调。
            var startingRounds = new List<StageNpc>();
            foreach (var npc in due)
            {
                if (!npc.Backpack.FinishRow()) continue;
                Trace(npc, "本方新轮");
                if (npc.IsActive) startingRounds.Add(npc);
            }
            foreach (var npc in startingRounds)
                if (npc.IsActive) npc.BeginBackpackRound();
            FlushChanges();
        }
    }
}
