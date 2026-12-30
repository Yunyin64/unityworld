using UnityWorld.Game.Data;

namespace UnityWorld.Core
{
    /// <summary>
    /// 单个属性条目：持有 statId、累加值、修正列表，并计算最终值
    /// 
    /// 三层值来源计算公式：
    /// Final = ((Define.DefaultValue + FlatSum) × (1 + PercentSum) + AddValue) → Override → Modifier Clamp → Define Min/Max
    /// </summary>
    public class StatEntry
    {
        // ── 字段 ─────────────────────────────────────────────
        private readonly  StatBlock _ownerBlock;
        private readonly string _statId;
        private float _addValue;
        private  List<StatModifier> _modifiers = new();
        private float _cachedFinalValue => (float)_ownerBlock.GetFinalCache()[_statId];
        private bool _isDirty = true;
        private long? _formulaRevision;

        // ── 属性 ─────────────────────────────────────────────

        /// <summary>属性 ID（用于查询 Define）</summary>
        public string StatId => _statId;

        /// <summary>累加账本值（支持财富、声望等累加型属性）</summary>
        public float AddValue
        {
            get => _addValue;
            set { _addValue = value; MarkDirty(); }
        }

        /// <summary>
        /// 最终值（有脏标记时重新计算）
        /// 计算顺序：
        ///   ① Define.DefaultValue 作为 base
        ///   ② (base + FlatSum) × (1 + PercentSum)
        ///   ③ + AddValue
        ///   ④ Override（如果存在）
        ///   ⑤ Modifier 的 ClampMin/ClampMax
        ///   ⑥ Define 的 MinValue/MaxValue（在 StatBlock.Get 中应用）
        /// </summary>
        public float FinalValue => ReadFinalValue(readOnly: false);

        // ── 构造 ────────────────────────────────────────────

        public StatEntry(string statId, StatBlock ownerBlock)
        {
            _statId = statId;
            _ownerBlock = ownerBlock;
            _addValue = 0f;
        }
        public List<StatModifier> GetModifiers() => _modifiers;

        // ── AddValue 操作 ───────────────────────────────────

        /// <summary>累加值（如财富+100、声望+10）</summary>
        public void Add(float amount)
        {
            _addValue += amount;
            MarkDirty();
        }

        /// <summary>设置累加值</summary>
        public void SetAdd(float value)
        {
            _addValue = value;
            MarkDirty();
        }

        // ── Modifier 操作 ───────────────────────────────────

        /// <summary>添加一个修正</summary>
        public void AddModifier(StatModifier modifier)
        {
            _modifiers.Add(modifier);
            MarkDirty();
        }

        /// <summary>移除本属性里指定来源的所有修正，返回实际移除的条数。</summary>
        public int RemoveModifiersBySource(string sourceId)
        {
            int removed = _modifiers.RemoveAll(m => m.SourceId == sourceId);
            if (removed > 0) MarkDirty();
            return removed;
        }

        /// <summary>移除所有修正</summary>
        public void ClearModifiers()
        {
            if (_modifiers.Count == 0) return;
            _modifiers.Clear();
            MarkDirty();
        }

        // ── 计算 ────────────────────────────────────────────

        private void MarkDirty()
        {
            _isDirty = true;
            _ownerBlock.MarkChanged();
        }

        /// <summary>读取条目及公式依赖，只有常规属性读取才回写基础缓存。</summary>
        internal float ReadFinalValue(bool readOnly, HashSet<string> evaluating = null, Func<string, float> contribution = null)
        {
            var revision = _ownerBlock.Revision;
            // 公式依赖可能有光环。即使基础值没改，当前阵容也可能已改变。
            if (!_isDirty && (!_formulaRevision.HasValue || (contribution == null && _formulaRevision == revision)))
                return _cachedFinalValue;

            var define = _ownerBlock.FindDefinition(_statId);
            // Primary 属性的基础值由 AddValue 承载，其他属性从定义读取默认值。
            float baseValue = define?.BaseType == StatBaseType.Primary ? 0f : define?.DefaultValue ?? 0f;
            var formula = define?.ExtraBase;
            bool hasFormula = !string.IsNullOrEmpty(formula);
            if (hasFormula)
                baseValue += EvaluateFormula(formula, readOnly, evaluating ?? new HashSet<string>(StringComparer.Ordinal), contribution);

            IEnumerable<StatModifier> modifiers = readOnly ? _modifiers.ToArray() : _modifiers;
            float result = Evaluate(baseValue, _addValue, modifiers);
            if (!readOnly)
            {
                _ownerBlock.GetFinalCache()[_statId] = result;
                _formulaRevision = hasFormula ? revision : null;
                _isDirty = false;
            }
            return result;
        }

        private float EvaluateFormula(string formula, bool readOnly, HashSet<string> evaluating, Func<string, float> contribution)
        {
            if (!evaluating.Add(_statId))
                throw new InvalidOperationException($"属性公式存在循环依赖：{_statId}");

            try
            {
                var expression = StatBlock.GetExpression(formula);
                expression.EvaluateParameter += (name, args) =>
                {
                    // 按公式实际使用的参数读取，先重算已经变化的依赖。
                    if (_ownerBlock.TryGetFormulaParameter(name, readOnly, evaluating, out var value, contribution))
                        args.Result = value;
                };
                return Convert.ToSingle(expression.Evaluate());
            }
            finally
            {
                evaluating.Remove(_statId);
            }
        }

        private static float Evaluate(float baseValue, float addValue, IEnumerable<StatModifier> modifiers)
        {
            // 累积 Modifier
            float flatSum = 0f;
            float percentSum = 0f;
            bool hasOverride = false;
            float overrideValue = 0f;
            float clampMin = float.MinValue;
            float clampMax = float.MaxValue;

            foreach (var mod in modifiers)
            {
                switch (mod.Type)
                {
                    case ModifierType.Flat:
                        flatSum += mod.Value;
                        break;
                    case ModifierType.Percent:
                        percentSum += mod.Value;
                        break;
                    case ModifierType.Override:
                        hasOverride = true;
                        overrideValue = mod.Value; // 多个 Override 取最后一个
                        break;
                    case ModifierType.ClampMin:
                        clampMin = MathF.Max(clampMin, mod.Value);
                        break;
                    case ModifierType.ClampMax:
                        clampMax = MathF.Min(clampMax, mod.Value);
                        break;
                }
            }

            // ② (base + FlatSum) × (1 + PercentSum)
            float result = (baseValue + flatSum) * (1f + percentSum);

            // ③ + AddValue
            result += addValue;

            // ④ Override（在 AddValue 之后！）
            if (hasOverride)
            {
                result = overrideValue;
            }

            // ⑤ Modifier 的 ClampMin/ClampMax
            result = MathF.Max(clampMin, MathF.Min(clampMax, result));

            // ⑥ Define 的 MinValue/MaxValue 硬夹紧在 StatBlock.Get 中应用
            return result;
        }
    }
}
