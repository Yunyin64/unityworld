using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// StageNpc 的 Modifier 管理逻辑（partial）：
    /// AddModifier / ModifierTick / RemoveModifier / EventMgr 触发器集成
    /// </summary>
    public partial class StageNpc
    {
        /// <summary>本场角色持有的状态实例</summary>
        private List<StageNpcModifier> Modifiers { get; set; } = new();
        /// <summary>为状态属性来源分配的序号</summary>
        private int modifierStatSource;

        /// <summary>
        /// 触发器事件监听者：接收 EventMgr 广播，处理 RemoveTriggerId 匹配的 Modifier。
        /// </summary>
        private DelegateEventListener modifierTriggerListener;

        /// <summary>当前已注册监听的 triggerId 集合（用于避免重复注册和正确注销）</summary>
        private Dictionary<string, int> triggerRefCounts = new();

        /// <summary>返回所有未过期的 Modifier</summary>
        public List<StageNpcModifier> GetAllModifiers()
        {
            return Modifiers.Where(m => !m.IsExpired() && m.LastRound >= Backpack.Round).ToList();
        }

        /// <summary>
        /// 创建当前 StageNpc 的 Modifier 调用上下文。
        /// </summary>
        private APIContext CreateModifierCtx(StageNpcModifier mod) => new APIContext
        {
            Caster = this,
            Scene = Scene,
        };

        /// <summary>
        /// 获取当前 StageNpc 的事件 ScopeKey。
        /// </summary>
        private ScopeKey GetModifierScope() => new ScopeKey(Scope.StageNpc, Id.ToString());

        /// <summary>
        /// 初始化 Modifier 触发器监听者。应在 StageNpc 初始化时调用。
        /// </summary>
        private void InitModifierTriggerListener()
        {
            modifierTriggerListener = new DelegateEventListener(OnModifierTriggerEvent);
        }

        // ══════════════════════════════════════════════════════════
        //  触发器事件响应
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// EventMgr 触发器回调：遍历 Modifiers，处理 RemoveTriggerId 匹配的 Modifier。
        /// </summary>
        private void OnModifierTriggerEvent(string eventId, ScopeKey scope, object args)
        {
            if (args is APIContext ctx && !ReferenceEquals(ctx.Scene, Scene)) return;
            if (Modifiers.Count == 0) return;

            var toRemove = new List<StageNpcModifier>();
            List<(string Id, long Before, long After)> elementChanges = null;

            foreach (var mod in Modifiers)
            {
                if (string.IsNullOrEmpty(mod.RemoveTriggerId)) continue;
                if (mod.RemoveTriggerId != eventId) continue;

                if (mod.ExpirePolicy == ExpirePolicy.TriggerBased)
                {
                    // TriggerBased：直接标记移除
                    toRemove.Add(mod);
                }
                else
                {
                    // 其他策略：减层，然后检查是否过期
                    bool isElementStatus = IsBaseElementStatus(mod.DefineId);
                    long before = isElementStatus ? ReadElementStacks(mod.DefineId) : 0;
                    // 正负数值层数都向 0 衰减一层。
                    if (mod.SignedStacks)
                        mod.CurrentStack -= Math.Sign(mod.CurrentStack);
                    else
                        mod.ReduceStack();
                    if (isElementStatus)
                    {
                        long after = ReadElementStacks(mod.DefineId);
                        if (before != after) (elementChanges ??= new()).Add((mod.DefineId, before, after));
                    }
                    if (mod.IsExpired())
                    {
                        toRemove.Add(mod);
                    }
                    else RefreshModifierStats(mod);
                }
            }

            foreach (var mod in toRemove)
            {
                DoRemoveModifier(mod);
                Log($"[Modifier] 触发器移除: {mod.DefineId} (trigger={eventId})");
            }

            // 先走完集合变更，监听者可在收到快照后重新添减状态。
            if (elementChanges != null)
                foreach (var (id, before, after) in elementChanges) DispatchElementStackChange(id, before, after);
        }

        // ══════════════════════════════════════════════════════════
        //  AddModifier
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// 添加局内 Modifier。使用正式 ID 和最后生效轮查找可叠层的实例。
        /// </summary>
        /// <param name="defineId">局内状态定义的 ID。</param>
        /// <param name="stacks">叠加层数（默认 1）。数值状态接受有符号层数。</param>
        /// <param name="duration">持续的局内 Tick 数。正值启用计时。</param>
        public void AddModifier(string defineId, int stacks = 1,float duration = -1)
            => AddModifierCore(defineId, stacks, duration, null);

        /// <summary>添加按持有者轮次到期的状态，有符号状态允许负层数。</summary>
        internal void AddRoundModifier(string defineId, int stacks, int rounds)
        {
            if (stacks != 0 && rounds >= 0) AddModifierCore(defineId, stacks, -1, rounds);
        }

        /// <summary>按定义处理免疫、叠加和计时，然后装载状态</summary>
        private void AddModifierCore(string defineId, int stacks, float duration, int? rounds)
        {
            var define = StageNpcModifierDefineMgr.Instance.Get(defineId);
            if (define == null) return;

            bool isElementStatus = IsBaseElementStatus(defineId);
            long before = isElementStatus ? ReadElementStacks(defineId) : 0;
            if (isElementStatus && stacks > 0 && TryConsumeElementImmunity(defineId)) return;
            var lastRound = GetLastEffectRound(Math.Max(0, rounds ?? define.DurationRounds));
            var existing = Modifiers.FirstOrDefault(m => m.SourceCard == null && m.DefineId == defineId && m.LastRound == lastRound
                && !m.Consumed && (!m.SignedStacks || !m.IsExpired()));
            if (existing != null)
            {
                if (existing.SignedStacks && stacks == 0) return;
                if (rounds.HasValue && stacks < 0 && !existing.SignedStacks) return;
                StackModifier(existing, stacks);
                if (isElementStatus) DispatchElementStackChange(defineId, before);
                return;
            }

            // 首次添加：从 Define 创建实例
            var modifier = StageNpcModifier.CreateModifier(define);
            modifier.Owner = this;
            modifier.InitializeLuaModifier();
            if (modifier.SignedStacks && stacks == 0) return;
            if (rounds.HasValue && stacks < 0 && !modifier.SignedStacks) return;
            modifier.CurrentStack = modifier.SignedStacks
                ? modifier.LimitSignedStacks(stacks)
                : isElementStatus && define.MaxStack > 0 ? Math.Min(stacks, define.MaxStack) : stacks;
            modifier.Duration = duration;
            modifier.LastRound = lastRound;
            if (modifier.StatModifiers.Count > 0) modifier.StatSource = $"battle-modifier:{++modifierStatSource}";

            modifier.CallLuaHook<bool>("Apply", modifier.env, CreateModifierCtx(modifier));
            Modifiers.Add(modifier);
            Scene?.ObserveBuff(modifier);
            RefreshModifierStats(modifier);
            Scene?.MarkPresentationEffect();

            // 注册触发器事件监听
            RegisterTriggerEvent(modifier);

            Log($"[Modifier] 添加: {defineId} (Stack={modifier.CurrentStack}, Duration={modifier.Duration}, Expire={modifier.ExpirePolicy})");
            if (isElementStatus) DispatchElementStackChange(defineId, before);
        }

        /// <summary>判断定义编号是否对应基础五行状态</summary>
        internal static bool IsBaseElementStatus(string defineId) =>
            ElementType.BaseElementBuff.Values.Any(pair => pair.Item1 == defineId || pair.Item2 == defineId);

        /// <summary>汇总指定五行状态的非负层数</summary>
        private long ReadElementStacks(string defineId) =>
            Modifiers.Where(modifier => modifier.DefineId == defineId).Sum(modifier => Math.Max(0L, modifier.CurrentStack));

        /// <summary>在五行状态总层数变化后派发层数事件</summary>
        private void DispatchElementStackChange(string defineId, long before, long? committedAfter = null)
        {
            long after = committedAfter ?? ReadElementStacks(defineId);
            if (before == after) return;
            // 角色先记下实际增量，场上卡再响应。消耗心火不回退累计值，候补期间也照常记录。
            if (after > before && defineId == ElementType.BaseElementBuff[ElementType.Huo].Item1)
                Flags.AddLong(TotalHuoGainedFlag, after - before);
            var ctx = new APIContext { Caster = this, Scene = Scene };
            ctx.Set("ChangedBuffId", defineId);
            ctx.Set("Before", before);
            ctx.Set("After", after);
            ctx.Set("Delta", after - before);
            Scene?.TriggerEvent("OnElementStackChanged", ctx);
        }

        /// <summary>消耗指定五行状态。固定费用不足时保持原状，按量结算只返回本次实扣层数。</summary>
        internal int ConsumeElementStacks(string id, int count, bool requireFull)
        {
            if (!IsBaseElementStatus(id) || count <= 0) return 0;
            var sources = GetAllModifiers().Where(m => m.DefineId == id).ToArray();
            int available = sources.Sum(m => m.CurrentStack);
            if (available == 0 || requireFull && available < count) return 0;

            int paid = !requireFull && count == 99 ? available : Math.Min(count, available);
            int remaining = paid;
            long before = ReadElementStacks(id);
            // 不同到期轮次可各有一份同名状态，整笔扣完再通知，监听者只看到一次实付。
            foreach (var source in sources)
            {
                int take = Math.Min(remaining, source.CurrentStack);
                ReduceElementStacks(source, take);
                remaining -= take;
                if (remaining == 0) break;
            }
            DispatchElementStackChange(id, before);
            return paid;
        }

        /// <summary>随机祛灵仍逐层选取并逐层通知。</summary>
        internal void ReduceElementModifier(StageNpcModifier modifier)
        {
            long before = ReadElementStacks(modifier.DefineId);
            ReduceElementStacks(modifier, 1);
            DispatchElementStackChange(modifier.DefineId, before);
        }

        private void ReduceElementStacks(StageNpcModifier modifier, int count)
        {
            modifier.ReduceStack(count);
            if (modifier.IsExpired()) DoRemoveModifier(modifier);
            else RefreshModifierStats(modifier);
            Scene?.MarkPresentationEffect();
        }

        /// <summary>消耗一层相应免疫，抵消本次五行状态添加</summary>
        private bool TryConsumeElementImmunity(string defineId)
        {
            var immunity = GetAllModifiers().FirstOrDefault(modifier => modifier.DefineId == $"ElementImmunity_{defineId}");
            if (immunity == null) return false;
            immunity.ReduceStack();
            if (immunity.IsExpired()) DoRemoveModifier(immunity);
            Scene?.MarkPresentationEffect();
            return true;
        }

        /// <summary>按实例的层数规则合并，再统一处理移除、刷新和 Lua 通知。</summary>
        private void StackModifier(StageNpcModifier modifier, int stacks)
        {
            var before = (modifier.CurrentStack, modifier.RemainingTime);
            if (modifier.SignedStacks)
            {
                modifier.CurrentStack = modifier.LimitSignedStacks((long)modifier.CurrentStack + stacks);
                if (modifier.CurrentStack == 0)
                {
                    DoRemoveModifier(modifier);
                    return;
                }
                if (modifier.RefreshOnStack && modifier.Duration > 0)
                    modifier.RemainingTime = modifier.Duration;
            }
            else
            {
                // 普通状态继续使用原有叠层规则，正向叠加前留足整数空间。
                stacks = Math.Min(stacks, int.MaxValue - Math.Max(0, modifier.CurrentStack));
                modifier.AddStack(stacks);
            }

            if (before != (modifier.CurrentStack, modifier.RemainingTime)) Scene?.MarkPresentationEffect();
            modifier.CallLuaHook<bool>("OnStack", modifier.env, CreateModifierCtx(modifier));
            RefreshModifierStats(modifier);
            Log($"[Modifier] 叠层: {modifier.DefineId} (Stack={modifier.CurrentStack})");
        }

        // ══════════════════════════════════════════════════════════
        //  ModifierTick
        // ══════════════════════════════════════════════════════════

        /// <summary>先推进所有状态的计时，再统一移除过期状态。</summary>
        public void ModifierTick()
        {
            if (Modifiers.Count == 0) return;
            foreach (var mod in Modifiers.ToArray()) mod.Tick();
            foreach (var mod in Modifiers.Where(c => c.IsExpired()).ToArray())
            {
                DoRemoveModifier(mod);
                Log($"[Modifier] 过期移除: {mod.DefineId}");
            }
        }

        // ══════════════════════════════════════════════════════════
        //  局内数值修正管线
        // ══════════════════════════════════════════════════════════

        /// <summary>先结算角色 Buff，再由场上有效卡牌修改同一份数值。单次 Buff 仍在本次结算后移除。</summary>
        public void ModifyHook(string hookName, APIContext ctx) => ModifyHook(hookName, ctx, null);

        // 已由调用方单独处理的来源卡可以跳过，其他卡仍按原在场顺序参与修正。
        internal void ModifyHook(string hookName, APIContext ctx, StageCard skipCard)
        {
            var active = GetAllModifiers();
            var hook = "Modify" + hookName;
            foreach (var mod in active)
            {
                if (mod.Consumed) continue;
                ctx.Set("Modifier", mod);
                mod.CallLuaHook<object>(hook, mod.env, ctx);
            }
            foreach (var card in Field.Where(c => c.HasHook(hook)).ToArray())
            {
                if (card == skipCard) continue;
                if (!card.HasFieldEffect) continue;
                ctx.Set("Modifier", card);
                card.InvokeOwnHook(hook, ctx);
            }
            // 全部命中的单次实例已失效，OnRemove 触发的新结算不会再次兑现它们。
            foreach (var mod in active)
                if (mod.Consumed) DoRemoveModifier(mod);
        }

        /// <summary>治疗、获盾和直接回蓝共用 Amount 参数，脚本可以读取本次基础点数。</summary>
        private int ModifyAmount(string hook, int amount, APIContext ctx)
        {
            ctx.Set("Amount", amount);
            ModifyHook(hook, ctx);
            return (int)Math.Clamp(ctx.GetValue("Amount", (long)amount), 0, int.MaxValue);
        }

        // ══════════════════════════════════════════════════════════
        //  RemoveModifier
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// 主动移除指定定义 ID 的所有实例，并对每个实例调用 Lua OnRemove。
        /// </summary>
        public void RemoveModifier(string defineId)
        {
            foreach (var modifier in Modifiers.Where(m => m.SourceCard == null && m.DefineId == defineId).ToArray())
            {
                DoRemoveModifier(modifier);
                Log($"[Modifier] 主动移除: {defineId}");
            }
        }

        /// <summary>按当前层数重建指定状态提供的属性修正</summary>
        private void RefreshModifierStats(StageNpcModifier modifier)
        {
            if (modifier.StatSource == null) return;
            Stats.RemoveModifiersBySource(modifier.StatSource);
            modifier.ApplyStats(Stats);
            Scene?.RecordLimits(this);
        }

        /// <summary>汇总指定有效局内状态的层数</summary>
        internal long ReadModifierAmount(string id)
            => GetAllModifiers().Where(modifier => modifier.SourceCard == null && modifier.DefineId == id).Sum(modifier => (long)modifier.CurrentStack);

        /// <summary>取出指定状态的累计层数并消费该状态</summary>
        private long ConsumeModifierAmount(string id)
        {
            var amount = ReadModifierAmount(id);
            if (amount > 0) RemoveModifier(id);
            return amount;
        }

        /// <summary>
        /// 移除状态时执行 Lua OnRemove、注销触发器监听并撤销属性修正。
        /// </summary>
        private void DoRemoveModifier(StageNpcModifier modifier)
        {
            // 有符号状态先离开集合，避免移除回调重入时消费旧实例或吞掉同 ID 的新状态。
            bool detachFirst = modifier.SignedStacks || modifier.Consumed;
            bool isElementStatus = IsBaseElementStatus(modifier.DefineId);
            long before = isElementStatus ? ReadElementStacks(modifier.DefineId) : 0;
            if (detachFirst && !Detach()) return;

            modifier.CallLuaHook<bool>("OnRemove", modifier.env, CreateModifierCtx(modifier));
            UnregisterTriggerEvent(modifier);
            if (modifier.StatSource != null)
            {
                Stats.RemoveModifiersBySource(modifier.StatSource);
                Scene?.RecordLimits(this);
            }
            if (!detachFirst) Detach();
            Scene?.MarkPresentationEffect();
            if (isElementStatus) DispatchElementStackChange(modifier.DefineId, before);

            bool Detach()
            {
                if (!Modifiers.Remove(modifier)) return false;
                Scene?.RecordBuff(modifier, removed: true);
                return true;
            }
        }

        // ══════════════════════════════════════════════════════════
        //  触发器事件注册/注销
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// 为 Modifier 的 RemoveTriggerId 注册 EventMgr 监听。
        /// 使用引用计数避免同一 triggerId 重复注册。
        /// </summary>
        private void RegisterTriggerEvent(StageNpcModifier modifier)
        {
            if (string.IsNullOrEmpty(modifier.RemoveTriggerId)) return;

            var triggerId = modifier.RemoveTriggerId;
            if (modifierTriggerListener == null) InitModifierTriggerListener();

            if (triggerRefCounts.TryGetValue(triggerId, out int count))
            {
                triggerRefCounts[triggerId] = count + 1;
            }
            else
            {
                triggerRefCounts[triggerId] = 1;
                EventMgr.Instance?.RegisterEvent(
                    $"StageNpc:{Id}:Modifier",
                    triggerId,
                    GetModifierScope(),
                    modifierTriggerListener);
            }
        }

        /// <summary>
        /// 注销 Modifier 的 RemoveTriggerId 监听。
        /// 引用计数归零时才真正从 EventMgr 注销。
        /// </summary>
        private void UnregisterTriggerEvent(StageNpcModifier modifier)
        {
            if (string.IsNullOrEmpty(modifier.RemoveTriggerId)) return;

            var triggerId = modifier.RemoveTriggerId;
            if (!triggerRefCounts.TryGetValue(triggerId, out int count)) return;

            count--;
            if (count <= 0)
            {
                triggerRefCounts.Remove(triggerId);
                EventMgr.Instance?.RemoveEvent(
                    triggerId,
                    GetModifierScope(),
                    modifierTriggerListener);
            }
            else
            {
                triggerRefCounts[triggerId] = count;
            }
        }
    }
}
