using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 一次闭关的连续背包运转。默认没有对手，时长由发起方提供，跨周不重建副本。
    /// 这里提供运转事实，功法进度和境界修为仍由 CultivationMgr 管理。
    /// </summary>
    public sealed class PracticeStage : Stage
    {
        private long accountedPoints;
        private int weeklyPoints;
        private decimal speed;

        // 直接 Init 的独立场景只产出运转事实。由修炼行为发起时，才绑定这一次的计分条件。
        internal BehaviorCard? ActionCard { get; private set; }
        // 绑定发起时的轮次和日期，不能把上一轮的结算交给同一修士的新培养。
        internal Train? Training { get; private set; }
        internal WorldDate? StartDate { get; private set; }
        internal int InitialUsage { get; private set; }
        internal PracticeResult? Settlement { get; set; }

        /// <summary>行动卡约定的培养周数，与世界周历分开。</summary>
        public int DurationWeeks { get; private set; }

        /// <summary>局内已经完整度过的培养周数。</summary>
        public int CompletedWeeks { get; private set; }

        /// <summary>本次闭关因场上卡牌的 SP 占用超过上限而停止。</summary>
        public bool StoppedBySp { get; private set; }

        /// <summary>本次闭关的基础练功收益，不受灵根速度加成影响。</summary>
        public long BasePoints => (long)weeklyPoints * CompletedWeeks;

        /// <summary>已完成各周的背包运转收益，暂未写入世界功法。</summary>
        public long OperationPoints { get; private set; }

        internal void BindAction(BehaviorCard card, Train? train, int weeks, int basePerWeek, decimal speedMultiplier)
        {
            ActionCard = card;
            Training = train;
            StartDate = train?.CurrentDate;
            InitialUsage = card.UsageCount;
            DurationWeeks = weeks;
            weeklyPoints = basePerWeek;
            speed = speedMultiplier;
        }

        /// <summary>准备一次单人闭关，创建独立的属性、配装与卡牌副本。</summary>
        public (bool Success, List<string> Issues) Init(int guid, Npc npc, int maxTicks) =>
            Init(guid, new[] { npc }, maxTicks);

        /// <summary>多名修士共享自然 Tick，各自按主功法扫描和补灵。</summary>
        public (bool Success, List<string> Issues) Init(int guid, IEnumerable<Npc> participants, int maxTicks) =>
            InitializeStage(guid, participants.ToArray(), maxTicks, "准备闭关");

        // 同批进出场全部提交后再算 SP。超限后不再开启下一轮或消耗同一 Tick 的剩余充能。
        protected override void FlushChanges()
        {
            base.FlushChanges();
            if (!StoppedBySp)
                StoppedBySp = OrderedParticipants.Any(npc => npc.GetSp() > npc.GetSpMax());
        }

        internal override bool CanAct(StageNpc npc) => !StoppedBySp;
        protected override bool ShouldStopScanning => StoppedBySp;

        protected override void BeginOpeningRounds()
        {
            base.BeginOpeningRounds();
            // 开场补灵也可能因灵力不足新增伤口，开场帧即为末帧。
            if (StoppedBySp) CheckEndConditions();
        }

        /// <summary>SP 超限或时长用尽时收功。行动照常耗时，只计入已完成整周的收益。</summary>
        public override void CheckEndConditions()
        {
            if (IsFinished) return;
            if (StoppedBySp) FinishStage();
            else base.CheckEndConditions();
            if (ActionCard == null) return;
            int weeks = (int)((long)CurrentTick * DurationWeeks / MaxTicks);
            if (weeks == CompletedWeeks) return;

            var actor = GetParticipants()[ActionCard.OwnerId];
            // 功法和其他卡都通过 GainCultivation 计分。对整周的动作合计乘一次倍率再取整。
            long total = actor.DirectPracticePoints;
            OperationPoints = checked(OperationPoints + (long)((total - accountedPoints) * speed));
            accountedPoints = total;
            CompletedWeeks = weeks;
        }

        /// <summary>连续运行到收功，返回各角色的主功法、实际生成量、消耗与伤口，不直接修改世界。</summary>
        public IReadOnlyList<StageSettlement> Run()
        {
            RunToEnd();
            return GetSettlements();
        }
    }
}
