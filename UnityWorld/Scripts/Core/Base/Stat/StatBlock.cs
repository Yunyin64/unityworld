using NCalc;
using UnityWorld.Game.Data;

namespace UnityWorld.Core
{
    /// <summary>
    /// 属性集合：管理所有 StatEntry，按 StatId（string）索引
    /// 
    /// 特性：
    /// - 惰性创建：无 Entry 时 Get 返回 Define.DefaultValue
    /// - Define 夹紧：Get 时应用 MinValue/MaxValue 硬夹紧
    /// </summary>
    public class StatBlock
    {
        /// <summary>空属性块（只读占位，用于 NPC 尚未注册时）</summary>
        public static readonly StatBlock Empty = new();
        private readonly Dictionary<string, StatEntry> _stats = new();

        // 只保留底数和独立来源。特质由持有表还原，功法加成由已领节点和正式配装还原。
        internal sealed record SavedEntry(float AddValue, StatModifier[] Modifiers);

        internal static bool IsDerivedSource(string source) =>
            source?.StartsWith("trait:", StringComparison.Ordinal) == true ||
            source?.StartsWith("gongfa:", StringComparison.Ordinal) == true;

        internal Dictionary<string, SavedEntry> SaveEntries() => _stats.ToDictionary(pair => pair.Key, pair =>
            new SavedEntry(pair.Value.AddValue, pair.Value.GetModifiers()
                .Where(mod => !IsDerivedSource(mod.SourceId)).ToArray()));

        internal void RestoreEntries(Dictionary<string, SavedEntry> entries)
        {
            foreach (var (id, saved) in entries)
            {
                var entry = GetOrCreateEntry(id);
                entry.SetAdd(saved.AddValue);
                foreach (var modifier in saved.Modifiers) entry.AddModifier(modifier);
            }
        }

        /// <summary>是否含有需要随实例保留的账本值或属性修正。</summary>
        internal bool HasInstanceChanges => _stats.Values.Any(entry => entry.AddValue != 0 || entry.GetModifiers().Count != 0);
        private readonly IReadOnlyDictionary<string, StatDefine> _definitions;

        public StatBlock() { }

        /// <summary>独立定义目录的临时属性块；不安装单例、不注册实体、不共享公式参数。</summary>
        public StatBlock(IEnumerable<StatDefine> definitions)
        {
            _definitions = definitions.ToDictionary(d => d.ID, StringComparer.Ordinal);
        }

        internal StatDefine FindDefinition(string statId) => _definitions != null
            ? (_definitions.TryGetValue(statId, out var definition) ? definition : null)
            : StatDefineMgr.Instance?.Get(statId);

        /// <summary>每次求值使用独立的表达式参数，以便公式读取其他公式。</summary>
        public static Expression GetExpression(string formulaStr) => new Expression(formulaStr);

        /// <summary>属性变化后，公式条目会在下次读取时重新求值。</summary>
        internal long Revision { get; private set; }

        internal void MarkChanged() => Revision++;

        // 仅有动态贡献的战斗快照需要保留最近一次求得的数值。观察端不会重新调用游戏脚本。
        private Dictionary<string, float> observedContributions;

        internal bool TryGetFormulaParameter(string statId, bool readOnly, HashSet<string> evaluating, out object value,
            Func<string, float> contribution = null)
        {
            // 公式沿用条目的计算值，定义的上下限由最外层读取应用。
            if (_stats.TryGetValue(statId, out var entry))
                value = entry.ReadFinalValue(readOnly, evaluating, contribution);
            else if (!_finalCache.TryGetValue(statId, out value))
            {
                var define = FindDefinition(statId);
                if (define == null) return false;
                value = define.DefaultValue;
            }

            if (contribution != null) value = Convert.ToSingle(value) + contribution(statId);
            return true;
        }
        private readonly Dictionary<string, object> _finalCache = new();

        public Dictionary<string, object> GetFinalCache() => _finalCache;
        public void InitType(string Type)
        {
            (_definitions?.Values ?? StatDefineMgr.Instance.GetAll()).Where(d => d.Type == Type && d.BaseType == StatBaseType.Primary).ToList().ForEach(d =>
            {
                var entry = GetOrCreateEntry(d.ID);
                entry.SetAdd(d.DefaultValue);
                if( string.IsNullOrEmpty(d.ExtraBase)) 
                GetFinalCache()[d.ID] = entry.FinalValue; 
            });
        }
        /// <summary>
        /// 获取属性最终值
        /// 
        /// 惰性创建逻辑：
        /// 1. 有 Entry → 计算 entry.FinalValue → 应用 Define 夹紧 → 返回
        /// 2. 无 Entry → 返回 Define.DefaultValue（应用夹紧）或 defaultValue
        /// </summary>
        public float Get(string statId, float defaultValue = 0f)
        {
            float rawValue;
            var define = FindDefinition(statId);
            if(define == null) return defaultValue;
            
            
            if (_stats.TryGetValue(statId, out var entry))
            {
                // 有 Entry：使用其 FinalValue
                rawValue = entry.FinalValue;
            }
            else
            {
                // 无 Entry：从 Define 读取 DefaultValue
                rawValue = define?.DefaultValue ?? defaultValue;
            }

            // 应用 Define 的 Min/Max 硬夹紧
            return ApplyDefineClamp(statId, rawValue);
        }

        // 同一查询函数既用于当前属性，也用于公式里的属性。保留 Get 作为不含 Hook 的基础读取。
        internal float GetModified(string statId, Func<string, float> query)
        {
            float Read(string id)
            {
                float value = query(id);
                if (value == 0) observedContributions?.Remove(id);
                else (observedContributions ??= new())[id] = value;
                return value;
            }

            return ReadValue(statId, 0f, Read);
        }

        /// <summary>
        /// 观察用只读查询：保留当前缓存有效性，不清脏、不写缓存，也不触发玩法 Hook。
        /// 读取公式及其依赖时也保留缓存状态；缺失条目沿用 Get 的默认值。
        /// </summary>
        public float GetReadOnly(string statId, float defaultValue = 0f)
            => ReadValue(statId, defaultValue, observedContributions is { Count: > 0 }
                ? id => observedContributions.GetValueOrDefault(id) : null);

        private float ReadValue(string statId, float defaultValue, Func<string, float> contribution)
        {
            var define = FindDefinition(statId);
            if (define == null) return defaultValue;

            var rawValue = _stats.TryGetValue(statId, out var entry)
                ? entry.ReadFinalValue(true, contribution: contribution)
                : define.DefaultValue;
            return ApplyDefineClamp(statId, rawValue + (contribution?.Invoke(statId) ?? 0f));
        }

        /// <summary>
        /// 永久修改属性基础值（仅 Primary 属性）
        /// 用于升级成长、永久道具、不可逆奖励等场景
        /// Derived 属性请勿调用此方法（其 Base 由公式驱动）
        /// </summary>
        public void AddBase(string statId, float amount)
        {
            var define = FindDefinition(statId);
            if (define == null) return;
            if (define.BaseType != StatBaseType.Primary)
            {
                LogMgr.Instance.Warn("StatBlock", $"尝试对非 Primary 属性 [{statId}] 调用 AddBase，已忽略。Derived 属性请使用公式驱动。");
                return;
            }
            var entry = GetOrCreateEntry(statId);
            entry.Add(amount);
            GetFinalCache()[statId] = entry.FinalValue;
        }

        /// <summary>
        /// 设置属性基础值（仅 Primary 属性）
        /// </summary>
        public void SetBase(string statId, float value)
        {
            var define = FindDefinition(statId);
            if (define == null) return;
            if (define.BaseType != StatBaseType.Primary)
            {
                LogMgr.Instance.Warn("StatBlock", $"尝试对非 Primary 属性 [{statId}] 调用 SetBase，已忽略。Derived 属性请使用公式驱动。");
                return;
            }
            var entry = GetOrCreateEntry(statId);
            entry.SetAdd(value);
            GetFinalCache()[statId] = entry.FinalValue;
        }

        /// <summary>
        /// 添加修正（惰性创建：不存在该属性时自动创建 Entry）
        /// </summary>
        public void AddModifier(string statId, StatModifier modifier)
        {
            var  entry = GetOrCreateEntry(statId);
            entry.AddModifier(modifier);
            GetFinalCache()[statId] = entry.FinalValue;
        }

        /// <summary>移除指定来源的所有修正，返回各属性实际移除的总条数。</summary>
        public int RemoveModifiersBySource(string sourceId)
        {
            int removed = 0;
            foreach (var entry in _stats.Values)
                removed += entry.RemoveModifiersBySource(sourceId);
            return removed;
        }

        /// <summary>
        /// 是否已有该属性的 Entry（不检查 Define 是否存在）
        /// </summary>
        public bool Has(string statId) => _stats.ContainsKey(statId);

        /// <summary>
        /// 获取底层 StatEntry（用于高级操作如 Add/Set，谨慎使用）
        /// 返回 null 表示无 Entry（但不代表该 Stat 不存在，可能只是惰性）
        /// </summary>
        public StatEntry GetEntry(string statId)
        {
            return _stats.TryGetValue(statId, out var entry) ? entry : null;
        }

        /// <summary>
        /// 获取或创建 StatEntry（用于 Add/Set 操作）
        /// </summary>
        public StatEntry GetOrCreateEntry(string statId)
        {
            if (!_stats.TryGetValue(statId, out var entry))
            {
                entry = new StatEntry(statId,this);
                _stats[statId] = entry;
                MarkChanged();
            }
            return entry;
        }

        // ── 私有方法 ─────────────────────────────────────────

        /// <summary>
        /// 应用 Define 的 MinValue/MaxValue 硬夹紧
        /// </summary>
        private float ApplyDefineClamp(string statId, float value)
        {
            var define = FindDefinition(statId);
            if (define == null) return value;

            if (define.MinValue.HasValue)
                value = MathF.Max(define.MinValue.Value, value);
            if (define.MaxValue.HasValue)
                value = MathF.Min(define.MaxValue.Value, value);

            return value;
        }

        /// <summary>创建一份独立的 StatBlock 快照（用于战斗等需要隔离的场景）</summary>
        public StatBlock Snapshot()
        {
            var copy = _definitions == null ? new StatBlock() : new StatBlock(_definitions.Values);
            foreach (var (id, entry) in _stats)
            {
                var newEntry = copy.GetOrCreateEntry(id);
                foreach (var mod in entry.GetModifiers()) newEntry.AddModifier(mod);
                newEntry.SetAdd(entry.AddValue);
            }
            foreach (var kv in _finalCache) copy.GetFinalCache()[kv.Key] = kv.Value;
            return copy;
        }
    }
}
