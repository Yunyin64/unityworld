using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Data;
namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// Trait 运行时管理器：按对象类型和编号管理持有实例与属性贡献。
    /// <para>
    /// 设计约定：<br/>
    /// - 静态定义数据由 <see cref="TraitDefineMgr"/> 负责，本类只管运行时实例。<br/>
    /// - 同一 TraitId 在一个对象上最多存在一个实例，层数用 <see cref="Trait.Stacks"/> 表示。<br/>
    /// - AddTrait / RemoveTrait 时立即写入 / 撤销 StatModifier。
    /// </para>
    /// </summary>
    public class TraitMgr:IDomainMgrBase
    {
        /// <summary>当前特质管理器</summary>
        public static TraitMgr? Instance { get; private set; }

        /// <summary>管理器名称</summary>
        public string Name => "TraitMgr";

        /// <summary>管理器说明，当前为空</summary>
        public string Desc => "";

        // 登记对象已有的表，同一对象只存一份持有数据。
        private readonly Dictionary<(string Type, int Id), (StatBlock? Stats, Dictionary<TraitId, Trait> Traits)> _traitTable = new();

        // 特质定义数据源（由外部注入）
        /// <summary>提供特质配置的数据管理器</summary>
        private IDataMgrBase<TraitDefine>? _traitDefineMgr;

        /// <summary>登记当前特质管理器实例</summary>
        public TraitMgr()
        {
            Instance = this;
        }

        /// <summary>连接当前加载的特质目录。</summary>
        public void Init() => _traitDefineMgr ??= TraitDefineMgr.Instance;

        /// <summary>注入特质定义数据源</summary>
        public void SetDefineMgr(IDataMgrBase<TraitDefine> traitDefineMgr) => _traitDefineMgr = traitDefineMgr;

        // ── 注册 ──────────────────────────────────────────

        /// <summary>登记对象、属性块及其持有表。</summary>
        public void Register(string type, int id, StatBlock? stats, Dictionary<TraitId, Trait> traits)
            => _traitTable.Add((type, id), (stats, traits));

        /// <summary>释放对象记录并撤销其特质属性贡献。</summary>
        public void Unregister(string type, int id)
        {
            if (!_traitTable.Remove((type, id), out var owner)) return;
            foreach (var trait in owner.Traits.Values)
                RevokeModifiers(owner.Stats, trait);
        }

        // ── 添加 ──────────────────────────────────────────

        /// <summary>授予特质并施加属性修正。由对象入口处理额外的玩法贡献。</summary>
        internal bool AddTrait(string type, int id, TraitId traitId)
        {
            if (!_traitTable.TryGetValue((type, id), out var owner) || owner.Traits.ContainsKey(traitId)) return false;
            var define = Find(traitId);
            if (define == null)
            {
                LogMgr.Instance.Warn("Trait {0}：定义不存在。", traitId);
                return false;
            }
            if (!Validate(type, owner.Stats, define)) return false;
            var conflict = GetDefinitions(type, id).FirstOrDefault(held => Conflicts(held, define));
            if (conflict != null)
            {
                LogMgr.Instance.Warn("Trait {0} 与已有特质 {1} 冲突。", define.ID, conflict.ID);
                return false;
            }

            var trait = new Trait(define.ID, id, define.DurationWeeks) { OwnerType = type };
            ApplyModifiers(owner.Stats, define);
            owner.Traits.Add(trait.Id, trait);
            return true;
        }

        // ── 移除 ──────────────────────────────────────────

        /// <summary>移除对象持有的特质并按来源撤销属性修正。</summary>
        internal bool RemoveTrait(string type, int id, TraitId traitId)
        {
            if (!_traitTable.TryGetValue((type, id), out var owner) || !owner.Traits.Remove(traitId, out var trait)) return false;
            RevokeModifiers(owner.Stats, trait);
            return true;
        }

        // ── 查询 ──────────────────────────────────────────

        /// <summary>获取对象持有的指定特质实例。</summary>
        public Trait? GetTrait(string type, int id, TraitId traitId)
            => _traitTable.TryGetValue((type, id), out var owner) ? owner.Traits.GetValueOrDefault(traitId) : null;

        /// <summary>获取对象当前持有的特质实例快照。</summary>
        public IReadOnlyCollection<Trait> GetTraits(string type, int id)
            => _traitTable.TryGetValue((type, id), out var owner) ? owner.Traits.Values.ToArray() : [];

        /// <summary>查询对象是否持有指定特质。</summary>
        public bool HasTrait(string type, int id, TraitId traitId) => GetTrait(type, id, traitId) != null;

        /// <summary>获取当前持有特质的定义，供显示和玩法读取描述、标记与参数。</summary>
        public IReadOnlyList<TraitDefine> GetDefinitions(string type, int id)
            => _traitTable.TryGetValue((type, id), out var owner)
                ? owner.Traits.Keys.Select(traitId => Find(traitId)).OfType<TraitDefine>().ToArray() : [];

        /// <summary>查询对象的有效特质是否提供指定标记。</summary>
        public bool HasFlag(string type, int id, string flag)
            => _traitTable.TryGetValue((type, id), out var owner) && owner.Traits.Keys.Any(traitId =>
                Find(traitId)?.Flags.Contains(flag, StringComparer.OrdinalIgnoreCase) == true);

        internal TraitDefine? Find(string id) => _traitDefineMgr!.Get(id);
        internal IEnumerable<TraitDefine> Definitions => _traitDefineMgr!.GetAll();

        // ── 存档恢复 ──────────────────────────────────────

        /// <summary>根据当前定义重建对象已持有特质的属性修正。</summary>
        public void ReapplyAll(string type, int id)
        {
            if (!_traitTable.TryGetValue((type, id), out var owner)) return;
            foreach (var trait in owner.Traits.Values)
            {
                RevokeModifiers(owner.Stats, trait);
                if (Find(trait.Id) is { } define && Validate(type, owner.Stats, define))
                    ApplyModifiers(owner.Stats, define);
            }
        }

        // ── Tick ──────────────────────────────────────────

        /// <summary>累计指定对象特质的秒计时。</summary>
        public void OnTick(string type, int id, float deltaTime)
        {
            if (!_traitTable.TryGetValue((type, id), out var owner)) return;

            foreach (var trait in owner.Traits.Values)
                trait.TickTime(deltaTime);
        }

        internal IEnumerable<Trait> TimedTraits() => _traitTable.Values.SelectMany(owner => owner.Traits.Values)
            .Where(trait => trait.RemainingWeeks > 0);

        internal void AdvanceWeek(IEnumerable<Trait> previous)
        {
            foreach (var trait in previous)
                if (ReferenceEquals(GetTrait(trait.OwnerType, trait.OwnerId, trait.Id), trait) && trait.AdvanceWeek())
                    TraitSystemEffect.RemoveExpired(trait);
        }

        // ── 内部工具 ──────────────────────────────────────

        internal static bool Conflicts(TraitDefine left, TraitDefine right)
            => left.Conflicts.Contains(right.ID, StringComparer.OrdinalIgnoreCase) ||
                right.Conflicts.Contains(left.ID, StringComparer.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(left.ExclusiveGroup) &&
                    string.Equals(left.ExclusiveGroup, right.ExclusiveGroup, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(left.ID, right.ID, StringComparison.OrdinalIgnoreCase));

        internal bool Validate(string type, StatBlock? stats, TraitDefine define)
        {
            string? field = null;
            if (string.IsNullOrWhiteSpace(type) || define.Type != type) field = nameof(define.Type);
            else if (string.IsNullOrWhiteSpace(define.Category)) field = nameof(define.Category);
            else if (define.DurationWeeks < -1 || define.DurationWeeks == 0) field = nameof(define.DurationWeeks);
            else if (define.Conflicts.Any(id => string.Equals(id, define.ID, StringComparison.OrdinalIgnoreCase) ||
                Find(id) == null)) field = nameof(define.Conflicts);
            else if (define.Numbers.Values.Any(value => !float.IsFinite(value))) field = nameof(define.Numbers);
            else if (define.StatModifiers.Any(item => stats?.FindDefinition(item.StatId)?.Type != type ||
                (!IsPercent(item) && !string.Equals(item.Type, "flat", StringComparison.OrdinalIgnoreCase)) ||
                !float.IsFinite(item.Value))) field = nameof(define.StatModifiers);
            if (field == null) return true;
            LogMgr.Instance.Warn("Trait {0} 的 {1} 配置对 {2} 无效。", define.ID, field, type);
            return false;
        }

        private static bool IsPercent(TraitModifierData item) => string.Equals(item.Type, "percent", StringComparison.OrdinalIgnoreCase);

        // 仙苗预览和真实持有共用修正器，保留属性公式、上限和来源语义。
        internal static void ApplyModifiers(StatBlock? stats, TraitDefine define)
        {
            var source = $"trait:{define.ID}";
            foreach (var item in define.StatModifiers)
                stats!.AddModifier(item.StatId, IsPercent(item) ? StatModifier.Percent(item.Value, source) : StatModifier.Flat(item.Value, source));
        }

        /// <summary>按特质来源键移除相关属性修正</summary>
        private static void RevokeModifiers(StatBlock? stats, Trait trait)
            => stats?.RemoveModifiersBySource($"trait:{trait.Id.Value}");

        

        /// <summary>保留时步回调</summary>
        public void Tick(float deltaTime)
        {
            
            
        }


        /// <summary>保留世界启动回调</summary>
        public void Begin()
        {
             
        }

        /// <summary>保留帧更新回调</summary>
        public void Update()
        {
             
        }

        /// <summary>保留渲染回调</summary>
        public void Render(float dt)
        {
             
        }

        /// <summary>释放本世界的对象登记。</summary>
        public void End()
        {
            _traitTable.Clear();
            Instance = null;
        }

    /// <summary>结束存档流程，当前无写入</summary>
    public IEnumerator Save()
        {
            yield break;
        }

    /// <summary>结束读档流程，当前无读取</summary>
    public IEnumerator Load()
        {
            yield break;
        }
    }
}
