namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// Trait（特质）运行时实例。
    /// <para>
    /// 设计约定：<br/>
    /// - 一个对象对同一个 TraitId 最多持有一个实例。<br/>
    /// - 叠加效果通过 <see cref="Stacks"/> 表示，由 TraitMgr/TraitSystem 管理。<br/>
    /// - 真实定义数据（名称、修正值等）存放在 TraitDefine，通过 TraitId 查询。
    /// </para>
    /// </summary>
    public class Trait
    {
        // ── 身份 ─────────────────────────────────────────

        /// <summary>对应的 TraitDefine.Id</summary>
        public TraitId Id { get; private init; }

        /// <summary>持有此 Trait 的对象编号。</summary>
        public int OwnerId { get; private init; }

        /// <summary>持有此特质的对象类型。</summary>
        public string OwnerType { get; init; } = "";

        // 来源随本次持有实例消亡。移除再授予时会得到新的实例，不沿用旧加赠资格。
        internal bool IsEraBonus { get; set; }

        // ── 运行时状态 ────────────────────────────────────

        /// <summary>
        /// 当前层数（叠加次数）。最大层数由 TraitDefine 约束。
        /// 初始为 1，移除时递减到 0 才真正销毁。
        /// </summary>
        public int Stacks { get; private set; } = 1;

        /// <summary>
        /// 累计持续时间（秒）。
        /// 由 TraitSystemTimer 在 Tick 中更新；永久 Trait 可忽略此字段。
        /// </summary>
        public float ElapsedTime { get; private set; } = 0f;

        // ── 构造 ─────────────────────────────────────────

        /// <summary>用特质编号和持有者编号构造实例</summary>
        public Trait(TraitId id, int ownerId)
        {
            Id = id;
            OwnerId = ownerId;
        }

        // ── 层数操作 ──────────────────────────────────────

        /// <summary>增加层数，返回当前层数</summary>
        public int AddStack(int count = 1)
        {
            Stacks += count;
            return Stacks;
        }

        /// <summary>减少层数，返回当前层数（不会低于 0）</summary>
        public int RemoveStack(int count = 1)
        {
            Stacks = Math.Max(0, Stacks - count);
            return Stacks;
        }

        // ── 计时器 ────────────────────────────────────────

        /// <summary>由 TraitSystemTimer 每帧调用，累计经过时间</summary>
        internal void TickTime(float deltaTime) => ElapsedTime += deltaTime;

        // ── 到期 ──────────────────────────────────────────

        /// <summary>是否已到期，由 TraitSystemTimer 标记，TraitSystemEffect 负责清除</summary>
        public bool IsExpired { get; private set; } = false;

        /// <summary>标记为已到期（由 TraitSystemTimer 调用）</summary>
        internal void MarkExpired() => IsExpired = true;

        // ── 工具 ─────────────────────────────────────────

        /// <summary>格式化特质编号、层数和持有者</summary>
        public override string ToString() => $"Trait({Id.Value} x{Stacks} owner={OwnerId})";

        // ── 世界周期限 ───────────────────────────────

        /// <summary>剩余真实世界周，-1 表示永久。</summary>
        public int RemainingWeeks { get; private set; } = -1;

        /// <summary>以特质编号、持有者编号及剩余周数创建实例。</summary>
        public Trait(TraitId id, int ownerId, int remainingWeeks) : this(id, ownerId)
        {
            RemainingWeeks = remainingWeeks;
        }

        /// <summary>真实世界周结算减一，返回是否到期。</summary>
        internal bool AdvanceWeek()
        {
            if (RemainingWeeks <= 0 || --RemainingWeeks != 0) return false;
            MarkExpired();
            return true;
        }

        /// <summary>复制实例的持有者与运行状态。</summary>
        internal Trait Clone()
        {
            var copy = new Trait(Id, OwnerId, RemainingWeeks)
            {
                OwnerType = OwnerType,
                IsEraBonus = IsEraBonus,
                Stacks = Stacks,
                ElapsedTime = ElapsedTime,
                IsExpired = IsExpired
            };
            return copy;
        }
    }
}
