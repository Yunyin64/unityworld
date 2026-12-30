using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// StageCard 的 CardModifier 管理逻辑（partial）：
    /// AddCardBuff / ModifierTick / RemoveCardBuff / GetStat 贡献 / 触发器移除
    /// </summary>
    public partial class StageCard
    {
        /// <summary>当前卡牌持有的状态修正</summary>
        private List<CardModifier> CardModifiers { get; set; } = new();

        /// <summary>卡牌状态移除事件的监听器</summary>
        private DelegateEventListener cardBuffTriggerListener;
        /// <summary>每种移除事件的修正器引用数，卡在候补期间也持续维护。</summary>
        private Dictionary<string, int> cardBuffTriggerRefCounts = new();

        /// <summary>为当前卡构造事件作用域键</summary>
        private ScopeKey GetCardScope() => new ScopeKey(Scope.StageCard, Id.ToString());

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
                if (string.IsNullOrEmpty(mod.RemoveTriggerId) || mod.RemoveTriggerId != eventId) continue;
                if (mod.ExpirePolicy == ExpirePolicy.TriggerBased)
                {
                    toRemove.Add(mod);
                    continue;
                }
                using var capacity = Scene?.ObserveAmmoCapacity(this);
                var before = mod.CurrentStack;
                mod.ReduceStack(1);
                if (mod.CurrentStack != before) Scene?.MarkPresentationEffect();
                if (mod.IsExpired()) toRemove.Add(mod);
            }

            foreach (var mod in toRemove)
            {
                DetachCardModifier(mod);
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
            foreach (var triggerId in cardBuffTriggerRefCounts.Keys)
                AttachCardBuffTrigger(triggerId);
        }

        /// <summary>离场时摘掉监听，保留卡持有的事件引用。</summary>
        private void StopCardBuffTriggers()
        {
            if (cardBuffTriggerListener == null) return;
            foreach (var triggerId in cardBuffTriggerRefCounts.Keys)
                EventMgr.Instance?.RemoveEvent(triggerId, GetCardScope(), cardBuffTriggerListener);
        }

        private void AttachCardBuffTrigger(string triggerId)
        {
            cardBuffTriggerListener ??= new DelegateEventListener(OnCardBuffTriggerEvent);
            EventMgr.Instance?.RegisterEvent(
                $"StageCard:{Id}:CardBuff", triggerId, GetCardScope(), cardBuffTriggerListener);
        }

        /// <summary>登记修正器的事件引用，场上卡的首个引用同时挂载监听。</summary>
        private void RegisterCardBuffTrigger(string triggerId)
        {
            if (string.IsNullOrEmpty(triggerId)) return;
            int count = cardBuffTriggerRefCounts.GetValueOrDefault(triggerId);
            cardBuffTriggerRefCounts[triggerId] = count + 1;
            if (count == 0 && HasFieldPlacement) AttachCardBuffTrigger(triggerId);
        }

        /// <summary>撤销移除事件引用，计数归零时卸载监听器</summary>
        private void UnregisterCardBuffTrigger(CardModifier modifier)
        {
            if (string.IsNullOrEmpty(modifier.RemoveTriggerId)) return;

            var triggerId = modifier.RemoveTriggerId;
            if (!cardBuffTriggerRefCounts.TryGetValue(triggerId, out int count)) return;

            count--;
            if (count <= 0)
            {
                cardBuffTriggerRefCounts.Remove(triggerId);
                if (cardBuffTriggerListener != null)
                    EventMgr.Instance?.RemoveEvent(triggerId, GetCardScope(), cardBuffTriggerListener);
            }
            else
            {
                cardBuffTriggerRefCounts[triggerId] = count;
            }
        }

        /// <summary>同一张卡的临时加值按实际点数累积，使用时只移除临时部分。</summary>
        internal void AddCardStatBuff(string statId, float value, bool untilUse)
        {
            string id = $"StatBuff_{statId}_{Id}";
            if (untilUse) id += "_UntilUse";
            if (!untilUse || CardModifiers.FirstOrDefault(mod => mod.Id == id) is not { } existing)
            {
                AddCardBuff(CardModifier.StatBuff(id, statId, value, untilUse));
                return;
            }

            // 一次加 1 点、另一次加 3 点应合计 4 点，不能按首次加值乘以次数。
            using var capacity = Scene?.ObserveAmmoCapacity(this);
            var entry = existing.StatModifiers[0];
            entry.Value += value;
            existing.StatModifiers[0] = entry;
            Scene?.MarkPresentationEffect();
        }

        /// <summary>添加卡牌修正，同 Id 已存在时叠层。</summary>
        public void AddCardBuff(CardModifier modifier)
        {
            if (modifier == null) return;
            if (modifier.StatModifiers != null)
                foreach (var stat in modifier.StatModifiers) StageStatValidation.RequireRegisteredStat(stat.StatId, nameof(Card));

            using var capacity = Scene?.ObserveAmmoCapacity(this);
            if (CardModifiers.FirstOrDefault(m => m.Id == modifier.Id) is { } existing)
            {
                var before = (existing.CurrentStack, existing.RemainingTime);
                existing.AddStack(modifier.CurrentStack);
                if (before != (existing.CurrentStack, existing.RemainingTime)) Scene?.MarkCardModifier(existing);
                Log($"[CardBuff] 叠层: {modifier.Id} (Stack={existing.CurrentStack})");
                return;
            }

            CardModifiers.Add(modifier);
            Scene?.MarkCardModifier(modifier);
            RegisterCardBuffTrigger(modifier.RemoveTriggerId);
            Log($"[CardBuff] 添加: {modifier.Id} (Stack={modifier.CurrentStack}, Expire={modifier.ExpirePolicy})");
        }

        // ══════════════════════════════════════════════════════════
        //  RemoveCardBuff
        // ══════════════════════════════════════════════════════════

        private void DetachCardModifier(CardModifier modifier)
        {
            using var capacity = Scene?.ObserveAmmoCapacity(this);
            UnregisterCardBuffTrigger(modifier);
            CardModifiers.Remove(modifier);
        }

        /// <summary>
        /// 主动移除指定 Id 的 CardModifier。未找到时静默跳过。
        /// </summary>
        public void RemoveCardBuff(string id)
        {
            var modifier = CardModifiers.FirstOrDefault(m => m.Id == id);
            if (modifier == null) return;
            DetachCardModifier(modifier);
            Scene?.MarkPresentationEffect();
            Log($"[CardBuff] 移除: {id}");
        }

        // ══════════════════════════════════════════════════════════
        //  ModifierTick
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// 每个自然 Tick 驱动所有 CardModifier：衰减时间、移除过期。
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
                DetachCardModifier(mod);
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
            float val = Scene == null || Stats == null ? base.GetStat(statId)
                : Stats.GetModified(statId, id => Scene.CollectModifierStat(this, id));
            // CardModifier 贡献（含 Flat/Percent/ClampMax/ClampMin/Override）
            val = ApplyCardModifierStat(statId, val);
            return val;
        }

        /// <summary>最终释放本卡的事件监听并清空引用。</summary>
        public void Cleanup()
        {
            StopCardBuffTriggers();
            cardBuffTriggerRefCounts.Clear();
        }
    }
}
