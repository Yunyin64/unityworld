using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public partial class StageCard
    {
        // 蓄灵属于单张局内卡实例，不进入世界卡数据，也不由背包重复保存。
        /// <summary>卡牌已接收的各枚灵元</summary>
        private readonly List<ElementType> assignedMana = new();

        /// <summary>当前已接收的灵元；对外只读，转移统一由背包协调。</summary>
        public IReadOnlyList<ElementType> AssignedElements => assignedMana.AsReadOnly();

        /// <summary>当前点亮份数，不包含仍在背包格上的灵元。</summary>
        public int LitCount => assignedMana.Count;

        /// <summary>当前蓄灵还缺指定颜色。</summary>
        public bool NeedsSpecificMana(ElementType element) =>
            element.Kind != BaseElementType.None
            && assignedMana.Count(e => e.Equals(element)) < GetManaCost().GetValueOrDefault(element);

        /// <summary>检查当前元素能否填入指定或通用费用。</summary>
        public bool CanAcceptMana(ElementType element)
        {
            if (!HasActiveAbility || IsPending || (HasConsume && ConsumeStack <= 0)
                || element.Kind == BaseElementType.None || element.Equals(ElementType.Dust)) return false;
            if (NeedsSpecificMana(element)) return true;
            var costs = GetManaCost();
            if (!element.IsBasic || !costs.TryGetValue(ElementType.None, out int generic)) return false;

            // 按现存灵元重算，剥离后指定色缺口和通用缺口都会随之恢复。
            int used = assignedMana.Count;
            foreach (var cost in costs)
                if (cost.Key.Kind != BaseElementType.None)
                    used -= Math.Min(cost.Value, assignedMana.Count(e => e.Equals(cost.Key)));
            return used < generic;
        }

        /// <summary>检查总份数与各指定色缺口，通用份额由额外五行支付。</summary>
        public bool HasActivationResources()
        {
            var costs = GetManaCost();
            return HasActiveAbility && LitCount > 0 && LitCount == costs.Values.Sum(n => (long)n)
                && costs.All(cost => cost.Key.Kind == BaseElementType.None
                    || assignedMana.Count(e => e.Equals(cost.Key)) >= cost.Value);
        }

        /// <summary>按当前实际蓄灵得出的等待阶段，供核心与主关键词共同读取。</summary>
        public StageCardPhase ChargePhase => HasActivationResources() ? StageCardPhase.Fulling : StageCardPhase.Waiting;

        // 活跃法宝可以边生效边蓄灵；只有等待扫描的卡随灵元变化切换阶段。
        /// <summary>在等待、充满或已结束阶段重新判断充能状态</summary>
        private void RefreshChargePhase()
        {
            if (Phase is StageCardPhase.Waiting or StageCardPhase.Fulling or StageCardPhase.Finished)
                SetPhase(ChargePhase);
        }

        /// <summary>背包和直接充入共用同一次接收。先提交蓄灵，随后才可能切换到充满阶段。</summary>
        internal bool TryReceiveMana(ElementType element, BackpackCell? source = null)
        {
            if (!CanAcceptMana(element)) return false;
            assignedMana.Add(element);
            Scene?.RecordCharge(this, source);
            // 最后一枚触发的新事件尚未编号，恰好在本次待命范围内。
            if (HasEventOpportunity) readyAfterEvent = Scene.LastEventId;
            RefreshChargePhase();
            return true;
        }

        /// <summary>列出当前可接收的元素，按元素名排序。</summary>
        public List<ElementType> GetChargeableManaElements() =>
            GetManaCost().Keys.Concat(ElementType.GeneratingCycle).Distinct()
                .OrderBy(element => element.ToString(), StringComparer.Ordinal)
                .Where(CanAcceptMana).ToList();

        /// <summary>提交一枚由效果提供的灵元，并在写入后广播充入事件。</summary>
        public bool TryChargeMana(ElementType element)
        {
            if (!TryReceiveMana(element)) return false;
            Scene.MarkPresentationEffect();
            DispatchManaCharged(element);
            return true;
        }

        /// <summary>按充入顺序移除匹配的卡上灵元。返回实际剥离数量。</summary>
        internal int StripAssignedMana(int amount, ElementType element)
        {
            var before = Scene?.CaptureCharge(assignedMana);
            int removed = 0;
            for (int i = 0; i < assignedMana.Count && removed < amount;)
            {
                if (element.Equals(ElementType.None) || assignedMana[i].Equals(element))
                {
                    assignedMana.RemoveAt(i);
                    removed++;
                }
                else i++;
            }

            if (removed > 0)
            {
                Scene?.RecordCharge(this, before: before);
                RefreshChargePhase();
                Scene?.MarkPresentationEffect();
            }
            return removed;
        }

        // 格上灵元转移时，先提交卡上蓄灵和原格状态，再通知监听者。
        /// <summary>派发充灵事件，附本次元素、总量及充满状态</summary>
        internal void DispatchManaCharged(ElementType element)
        {
            var ctx = CreateCtx();
            // 使用事件专用字段，动作包装也会向共享上下文写入 Element。
            ctx.Set("ChargedElement", element.Kind.ToString());
            ctx.Set("LitCount", LitCount);
            ctx.Set("IsFullyCharged", HasActivationResources());
            Scene?.TriggerEvent("OnManaCharged", ctx);
        }

        /// <summary>成功使用或离场后清空蓄灵；重新入场从空状态开始，不再额外支付灵元。</summary>
        internal void ClearAssignedMana()
        {
            assignedMana.Clear();
            RefreshChargePhase();
        }

        /// <summary>按实付总量和元素分组派发耗灵事件</summary>
        private void DispatchManaUsed(IReadOnlyList<ElementType> paidMana, APIContext trigger)
        {
            if (paidMana.Count == 0) return;

            // 记录提交前的实付。Lua 监听不依赖表现录制，也不从已清空的卡读账。
            var paid = paidMana.GroupBy(element => element.Kind.ToString())
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
            var payment = trigger == null ? CreateCtx() : trigger.CreateContextFromCard(this, Scene);
            payment.Set("Total", paidMana.Count);
            payment.Set("Kinds", paid.Count);
            foreach (var pair in paid) payment.Set("Paid" + pair.Key, pair.Value);
            Scene.TriggerEvent("OnManaUsed", payment);
        }
    }
}
