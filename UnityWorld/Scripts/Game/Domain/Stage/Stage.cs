using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 一次独立的局内运转。参与者共享时间和随机序列，各自保留背包进度与轮次。
    /// 具体玩法只在批次边界处理交互，并决定何时结束、怎样结算。
    /// </summary>
    public abstract partial class Stage : GameEntityBase, ISoulBase
    {
        private StagePhase phase = StagePhase.Idle;

        /// <summary>本场的随机数数据。</summary>
        public SoulData Soul { get; private set; }

        /// <summary>从本场随机序列取一个从零开始的候选索引。</summary>
        public int RandomIndex(int count) => Soul.Random(0, count);

        /// <summary>本场允许推进的最大 Tick 数。</summary>
        public int MaxTicks { get; private set; }

        /// <summary>本场独立的计时器。</summary>
        public Ticks Ticks { get; } = new();
        /// <summary>本场已推进的自然 Tick 数。</summary>
        public int CurrentTick => (int)Ticks["Current"];

        /// <summary>扫描一批消耗的进度，适用于逐行、逐列和扩圈。</summary>
        public int TicksPerRow { get; init; } = 10;

        /// <summary>本场是否已结束。</summary>
        public bool IsFinished => phase == StagePhase.Finished;

        internal bool IsRunning => phase == StagePhase.Running;

        // 延迟发动和观察都只在退出本次操作时恢复来源或封存变化。
        private sealed class ScopeExit(Action finish) : IDisposable
        {
            /// <summary>结束本次局部操作。</summary>
            public void Dispose() => finish();
        }

        /// <summary>先检查所有配装，再一次性建立局内副本。玩法状态由调用方在成功后登记。</summary>
        protected (bool Success, List<string> Issues) InitializeStage(int guid, IReadOnlyList<Npc> participants,
            int maxTicks, string operation)
        {
            var validation = ValidationMgr.Instance!.Validate(operation, () =>
            {
                var issues = new List<string>();
                var ids = new HashSet<int>();
                if (phase != StagePhase.Idle) issues.Add("本场已初始化。");
                if (maxTicks < 1) issues.Add("本场时长必须至少为 1 Tick。");
                if (TicksPerRow < 1) issues.Add("每批扫描必须至少消耗 1 Tick 进度。");
                if (participants.Count == 0) issues.Add("本场至少需要一名参与者。");
                foreach (var npc in participants)
                {
                    if (!ids.Add(npc.Id)) issues.Add($"本场重复登记角色 {npc.Id}。");
                    foreach (string issue in npc.ValidateBackpackLayout().Issues)
                        issues.Add($"角色 {npc.Id}：{issue}");
                }
                return (issues.Count == 0, issues);
            });
            if (!validation.Success) return validation;

            MaxTicks = maxTicks;
            InitParticipants(participants);
            Soul = new SoulData(guid);
            phase = StagePhase.Initialized;
            return validation;
        }

        /// <summary>初始化场上卡和候补脚本，再建立玩法所需的目标关系。</summary>
        public void PreStart()
        {
            // 手动推进后可以接着连续运行。已装配的卡不能再挂一次监听。
            if (phase != StagePhase.Initialized) return;
            foreach (var npc in OrderedParticipants) npc.PreStart();
            AssignTargets();
            phase = StagePhase.PreStarted;
        }

        /// <summary>先启动所有角色，再通知初始卡入场，最后进入各自的第一轮。</summary>
        public void Start()
        {
            if (phase != StagePhase.PreStarted) return;
            foreach (var npc in OrderedParticipants) npc.StartFieldCards();
            RefreshAuras(conditional: false);
            foreach (var npc in OrderedParticipants) npc.InitData();
            RefreshAuras(conditional: true);
            phase = StagePhase.Running;
            // 入场回调可能改变场上牌。先固定本次需要通知的初始阵容。
            foreach (var card in OrderedParticipants.SelectMany(npc => npc.GetField()).ToArray())
                NotifyCardEnteredField(card);
            BeginOpeningRounds();
        }

        /// <summary>推进一个自然 Tick。同刻到期的各背包先各扫一批，再处理额外充能。</summary>
        public void Tick()
        {
            if (!IsRunning) return;
            Ticks.Tick();
            foreach (var npc in OrderedParticipants) npc.DestroyMarkedCards();

            // 先统一推进时钟。任何角色在回调中新增的速度效果都从下个自然 Tick 生效。
            foreach (var npc in ActiveParticipants) npc.Backpack.AdvanceNaturalTick();
            foreach (var npc in ActiveParticipants) npc.Tick();
            var tickContext = new APIContext();
            tickContext.Set("Tick", CurrentTick);
            TriggerEvent("OnTick", tickContext);
            FlushChanges();
            AssignTargets();

            ScanReadyBatches();

            AssignTargets();
            if (!IsFinished) CheckEndConditions();
            foreach (var npc in ActiveParticipants) npc.Refresh();
        }

        /// <summary>连续运转到结束。需要回放时，在开场和每个完整 Tick 后取帧，包含清理前的末帧。</summary>
        public void RunToEnd(Action? captureFrame = null)
        {
            try
            {
                if (captureFrame != null) EnablePresentationRecording(true);
                PreStart();
                Start();
                captureFrame?.Invoke();
                while (IsRunning)
                {
                    Tick();
                    captureFrame?.Invoke();
                }
            }
            finally
            {
                Cleanup();
            }
        }

        /// <summary>默认按时长结束。最后一个 Tick 的所有到期批次都可以完成。</summary>
        public virtual void CheckEndConditions()
        {
            if (!IsFinished && CurrentTick >= MaxTicks) FinishStage();
        }

        /// <summary>先关闭发动入口，再依次处理收尾与临时卡销毁，之后才可汇总结果。</summary>
        protected void FinishStage()
        {
            SetPhaseFinished();
            foreach (var npc in OrderedParticipants) EndParticipant(npc);
            foreach (var npc in OrderedParticipants) npc.ClearAuras();
            foreach (var npc in OrderedParticipants) npc.DestroyMarkedCards();
            settlements = Array.AsReadOnly(OrderedParticipants.Select(npc => npc.CollectSettlement()).ToArray());
        }

        /// <summary>释放局内监听和未消费的事件，不向大世界提交结果。</summary>
        public void Cleanup()
        {
            foreach (var npc in OrderedParticipants) npc.Cleanup();
            eventQueue.Clear();
            EnablePresentationRecording(false);
        }

        // 单人、协作场景默认没有对手。需要交互的玩法自行安排目标，不在此处猜测阵营。
        internal virtual bool CanAct(StageNpc npc) => true;
        internal virtual StageNpc GetTarget(StageNpc npc) => null;
        protected virtual void AssignTargets() { }
        protected virtual void EndParticipant(StageNpc npc) => npc.End();

        protected virtual void BeginOpeningRounds()
        {
            foreach (var npc in ActiveParticipants) npc.BeginBackpackRound(opening: true);
            FlushChanges();
        }

        protected virtual void FlushChanges()
        {
            foreach (var npc in OrderedParticipants) npc.DealFieldChange();
            RefreshAuras();
            foreach (var npc in OrderedParticipants) npc.ClampResources();
        }

        internal void SetPhaseFinished() => phase = StagePhase.Finished;
    }
}
