using UnityWorld.Core;

namespace UnityWorld.Game.Domain.Combat
{
    /// <summary>
    /// CombatCard 的 CardModifier 管理逻辑（partial）：
    /// AddCardBuff / ModifierTick / RemoveCardBuff / GetStat 贡献 / 触发器移除
    /// </summary>
    public partial class CombatCard
    {
        /// <summary>当前卡牌持有的状态修正</summary>
        private List<CardModifier> CardModifiers { get; set; } = new();

        /// <summary>卡牌状态移除事件的监听器</summary>
        private DelegateEventListener _cardBuffTriggerListener;
        /// <summary>每种移除事件的修正器引用数，卡在候补期间也持续维护。</summary>
        private Dictionary<string, int> _cardBuffTriggerRefCounts = new();

        /// <summary>为当前卡构造事件作用域键</summary>
        private ScopeKey GetCardScope() => new ScopeKey(Scope.CombatCard, Id.ToString());

        private bool HasFieldPlacement => Owner?.Backpack?.Placements.ContainsKey(Id) == true;

        // ══════════════════════════════════════════════════════════
        //  触发器事件响应
        // ══════════════════════════════════════════════════════════

        /// <summary>处理同场移除事件并移除匹配的卡牌状态</summary>
        private void OnCardBuffTriggerEvent(string eventId, ScopeKey scope, object args)
        {
            if (args is APIContext ctx && !ReferenceEquals(ctx.Scene, Scene)) return;
            if (!HasFieldPlacement || CardModifiers.Count == 0) return;
            using var presentation = Scene?.BeginPresentationEffect(this, "CardBuffTrigger:" + eventId);

            var toRemove = new List<CardModifier>();

            foreach (var mod in CardModifiers)
            {
                if (string.IsNullOrEmpty(mod.RemoveTriggerId)) continue;
                if (mod.RemoveTriggerId != eventId) continue;

                if (mod.ExpirePolicy == ExpirePolicy.TriggerBased)
                {
                    toRemove.Add(mod);
                }
                else
                {
                    var before = mod.CurrentStack;
                    mod.ReduceStack(1);
                    if (mod.CurrentStack != before) Scene?.MarkPresentationEffect();
                    if (mod.IsExpired())
                    {
                        toRemove.Add(mod);
                    }
                }
            }

            foreach (var mod in toRemove)
            {
                UnregisterCardBuffTrigger(mod);
                CardModifiers.Remove(mod);
                Scene?.MarkPresentationEffect();
                Log($"[CardBuff] 触发器移除: {mod.Id} (trigger={eventId})");
            }
            presentation?.Complete();
        }

        // ══════════════════════════════════════════════════════════
        //  触发器注册/注销
        // ══════════════════════════════════════════════════════════

        /// <summary>入场时按现有引用挂回每种事件的监听。</summary>
        private void StartCardBuffTriggers()
        {
            if (!HasFieldPlacement) return;
            foreach (var triggerId in _cardBuffTriggerRefCounts.Keys)
                AttachCardBuffTrigger(triggerId);
        }

        /// <summary>离场时摘掉监听，保留卡持有的事件引用。</summary>
        private void StopCardBuffTriggers()
        {
            if (_cardBuffTriggerListener == null) return;
            foreach (var triggerId in _cardBuffTriggerRefCounts.Keys)
                EventMgr.Instance?.RemoveEvent(triggerId, GetCardScope(), _cardBuffTriggerListener);
        }

        private void AttachCardBuffTrigger(string triggerId)
        {
            _cardBuffTriggerListener ??= new DelegateEventListener(OnCardBuffTriggerEvent);
            EventMgr.Instance?.RegisterEvent(
                $"CombatCard:{Id}:CardBuff", triggerId, GetCardScope(), _cardBuffTriggerListener);
        }

        /// <summary>登记修正器的事件引用，场上卡的首个引用同时挂载监听。</summary>
        private void RegisterCardBuffTrigger(string triggerId)
        {
            if (string.IsNullOrEmpty(triggerId)) return;
            int count = _cardBuffTriggerRefCounts.GetValueOrDefault(triggerId);
            _cardBuffTriggerRefCounts[triggerId] = count + 1;
            if (count == 0 && HasFieldPlacement) AttachCardBuffTrigger(triggerId);
        }

        /// <summary>撤销移除事件引用，计数归零时卸载监听器</summary>
        private void UnregisterCardBuffTrigger(CardModifier modifier)
        {
            if (string.IsNullOrEmpty(modifier.RemoveTriggerId)) return;

            var triggerId = modifier.RemoveTriggerId;
            if (!_cardBuffTriggerRefCounts.TryGetValue(triggerId, out int count)) return;

            count--;
            if (count <= 0)
            {
                _cardBuffTriggerRefCounts.Remove(triggerId);
                if (_cardBuffTriggerListener != null)
                    EventMgr.Instance?.RemoveEvent(triggerId, GetCardScope(), _cardBuffTriggerListener);
            }
            else
            {
                _cardBuffTriggerRefCounts[triggerId] = count;
            }
        }

        // ══════════════════════════════════════════════════════════
        //  AddCardBuff
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// 添加 CardModifier。同 Id 已存在时执行叠层逻辑。
        /// </summary>
        public void AddCardBuff(CardModifier modifier)
        {
            if (modifier == null) return;
            if (modifier.StatModifiers != null)
                foreach (var stat in modifier.StatModifiers) CombatStatValidation.RequireRegisteredStat(stat.StatId, nameof(Card));

            // 查重：同 Id 叠层
            var existing = CardModifiers.FirstOrDefault(m => m.Id == modifier.Id);
            if (existing != null)
            {
                var before = (existing.CurrentStack, existing.RemainingTime);
                existing.AddStack(modifier.CurrentStack);
                if (before != (existing.CurrentStack, existing.RemainingTime) && HasPresentationContribution(existing)) Scene?.MarkPresentationEffect();
                Log($"[CardBuff] 叠层: {modifier.Id} (Stack={existing.CurrentStack})");
                return;
            }

            CardModifiers.Add(modifier);
            if (HasPresentationContribution(modifier)) Scene?.MarkPresentationEffect();
            RegisterCardBuffTrigger(modifier.RemoveTriggerId);
            Log($"[CardBuff] 添加: {modifier.Id} (Stack={modifier.CurrentStack}, Expire={modifier.ExpirePolicy})");
        }
        /// <summary>判断状态是否有可影响回放的属性贡献</summary>
        private static bool HasPresentationContribution(CardModifier modifier) => modifier.StatModifiers?.Any(s =>
            s.Value != 0 || s.Type is ModifierType.Override or ModifierType.ClampMin or ModifierType.ClampMax) == true;

        // ══════════════════════════════════════════════════════════
        //  RemoveCardBuff
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// 主动移除指定 Id 的 CardModifier。未找到时静默跳过。
        /// </summary>
        public void RemoveCardBuff(string id)
        {
            var modifier = CardModifiers.FirstOrDefault(m => m.Id == id);
            if (modifier == null) return;
            UnregisterCardBuffTrigger(modifier);
            CardModifiers.Remove(modifier);
            Scene?.MarkPresentationEffect();
            Log($"[CardBuff] 移除: {id}");
        }

        // ══════════════════════════════════════════════════════════
        //  ModifierTick
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// 每战斗 Tick 驱动所有 CardModifier：衰减时间、移除过期。
        /// </summary>
        public void CardModifierTick()
        {
            if (CardModifiers.Count == 0) return;

            foreach (var mod in CardModifiers)
            {
                if (mod.ExpirePolicy == ExpirePolicy.TimeBased || mod.ExpirePolicy == ExpirePolicy.TimeOrStack)
                {
                    if (mod.RemainingTime > 0)
                        mod.RemainingTime--;
                }
            }

            var toRemove = CardModifiers.Where(m => m.IsExpired()).ToList();
            foreach (var mod in toRemove)
            {
                UnregisterCardBuffTrigger(mod);
                CardModifiers.Remove(mod);
                Log($"[CardBuff] 过期移除: {mod.Id}");
            }
        }

        // ══════════════════════════════════════════════════════════
        //  Stat 贡献
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// 累计所有 CardModifier 对指定属性的贡献，按 ModifierType 分层计算。
        /// 计算顺序：Flat → Percent → ClampMin → ClampMax → Override
        /// </summary>
        public float ApplyCardModifierStat(string statId, float baseValue)
        {
            float flat = 0f;
            float percent = 0f;
            float? clampMax = null;
            float? clampMin = null;
            float? overrideVal = null;

            foreach (var mod in CardModifiers)
            {
                if (mod.StatModifiers == null) continue;
                foreach (var entry in mod.StatModifiers)
                {
                    if (entry.StatId != statId) continue;
                    float val = entry.Value * mod.CurrentStack;
                    switch (entry.Type)
                    {
                        case ModifierType.Flat:
                            flat += val;
                            break;
                        case ModifierType.Percent:
                            percent += val;
                            break;
                        case ModifierType.ClampMax:
                            clampMax = clampMax.HasValue ? Math.Min(clampMax.Value, val) : val;
                            break;
                        case ModifierType.ClampMin:
                            clampMin = clampMin.HasValue ? Math.Max(clampMin.Value, val) : val;
                            break;
                        case ModifierType.Override:
                            overrideVal = val;
                            break;
                    }
                }
            }

            if (overrideVal.HasValue) return overrideVal.Value;

            float result = (baseValue + flat) * (1f + percent);
            if (clampMin.HasValue) result = Math.Max(result, clampMin.Value);
            if (clampMax.HasValue) result = Math.Min(result, clampMax.Value);
            return result;
        }

        /// <summary>
        /// 获取属性最终值（含全场 Modifier OnModifierStat hook 贡献）。
        /// hook 内部读属性应使用 Stats.Get()（裸值）避免递归。
        /// </summary>
        public override float GetStat(string statId)
        {
            float val = base.GetStat(statId);
            // 全场 NpcModifier 的 OnModifierStat hook 贡献
            if (Owner?.Scene != null)
                val += Owner.Scene.CollectModifierStat(this, statId);
            // CardModifier 贡献（含 Flat/Percent/ClampMax/ClampMin/Override）
            val = ApplyCardModifierStat(statId, val);
            return val;
        }

        /// <summary>最终释放本卡的事件监听并清空引用。</summary>
        public void Cleanup()
        {
            StopCardBuffTriggers();
            _cardBuffTriggerRefCounts.Clear();
        }
    }
}
