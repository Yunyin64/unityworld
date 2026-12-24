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

        /// <summary>本场已推进的自然 Tick 数。</summary>
        public int CurrentTick { get; private set; }

        /// <summary>扫描一批消耗的进度，适用于逐行、逐列和扩圈。</summary>
        public int TicksPerRow { get; init; } = 10;

        /// <summary>本场是否已结束。</summary>
        public bool IsFinished => phase == StagePhase.Finished;

        internal bool IsRunning => phase == StagePhase.Running;

        /// <summary>先检查所有配装，再一次性建立局内副本。玩法状态由调用方在成功后登记。</summary>
        protected (bool Success, List<string> Issues) InitializeStage(int guid, IReadOnlyList<Npc> participants,
            int maxTicks, string operation)
        {
            AssertPhase(StagePhase.Idle, nameof(InitializeStage));
            if (maxTicks < 1) throw new ArgumentOutOfRangeException(nameof(maxTicks));
            if (TicksPerRow < 1) throw new ArgumentOutOfRangeException(nameof(TicksPerRow));

            var validation = ValidationMgr.Instance!.Validate(operation, () =>
            {
                var issues = new List<string>();
                var ids = new HashSet<int>();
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
            AssertPhase(StagePhase.Initialized, nameof(PreStart));
            foreach (var npc in OrderedParticipants) npc.PreStart();
            AssignTargets();
            phase = StagePhase.PreStarted;
        }

        /// <summary>先启动所有角色，再通知初始卡入场，最后进入各自的第一轮。</summary>
        public void Start()
        {
            AssertPhase(StagePhase.PreStarted, nameof(Start));
            foreach (var npc in OrderedParticipants) npc.Start();
            phase = StagePhase.Running;
            // 入场回调可能改变场上牌。先固定本次需要通知的初始阵容。
            foreach (var card in OrderedParticipants.SelectMany(npc => npc.GetField()).ToArray())
                NotifyCardEnteredField(card);
            BeginOpeningRounds();
        }

        /// <summary>推进一个自然 Tick。同刻到期的各背包先各扫一批，再处理额外充能。</summary>
        public void Tick()
        {
            AssertPhase(StagePhase.Running, nameof(Tick));
            CurrentTick++;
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

        /// <summary>从已初始化状态连续运转到结束。手动推进时由调用方负责 Cleanup。</summary>
        public void RunToEnd()
        {
            try
            {
                PreStart();
                Start();
                while (!IsFinished) Tick();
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
            foreach (var npc in OrderedParticipants) npc.DestroyMarkedCards();
            settlements = Array.AsReadOnly(OrderedParticipants.Select(npc => npc.CollectSettlement()).ToArray());
        }

        /// <summary>释放局内监听和未消费的事件，不向大世界提交结果。</summary>
        public void Cleanup()
        {
            foreach (var npc in OrderedParticipants) npc.Cleanup();
            eventQueue.Clear();
            ClearPresentationEvents();
            queuedPresentationOrigins.Clear();
        }

        // 单人、协作场景默认没有对手。需要交互的玩法自行安排目标，不在此处猜测阵营。
        internal virtual bool CanAct(StageNpc npc) => true;
        internal virtual StageNpc GetTarget(StageNpc npc) => null;
        internal virtual bool IsPending(StageCard card) => false;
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
            foreach (var npc in OrderedParticipants) npc.ClampResources();
        }

        internal void SetPhaseFinished() => phase = StagePhase.Finished;

        private void AssertPhase(StagePhase expected, string methodName)
        {
            if (phase != expected)
                throw new InvalidOperationException($"{GetType().Name}.{methodName} 需要阶段 [{expected}]，当前为 [{phase}]。");
        }
    }
}
