namespace UnityWorld.Game.Domain
{
    public partial class StageCard
    {
        /// <summary>存储本场卡牌的剩余弹药</summary>
        private int currentAmount = -1;

        /// <summary>本场余弹。同一张卡重新入场沿用余弹，无弹药机制时为 -1。</summary>
        public int CurrentAmount
        {
            get => currentAmount;
            set
            {
                int max = GetAmountMax();
                int next = max < 0 ? -1 : Math.Clamp(value, 0, max);
                int before = currentAmount;
                if (before == next) return;
                currentAmount = next;
                Scene?.RecordCardEffect<int?>(this, nameof(CurrentAmount), before < 0 ? null : before, next < 0 ? null : next);
                if (before > 0 && next == 0)
                    Scene?.TriggerEvent("OnAmmoExhausted", CreateCtx("Amount", before));
            }
        }

        /// <summary>已配置弹药的卡按定义底值和本场属性修正计算容量。</summary>
        public override int GetAmountMax() => IsAmount
            ? CalculateAmmoCapacity(GetStat("AmountMaxAdd"))
            : -1;

        /// <summary>展示可只读求出的弹药上限。若场上修正需要玩法回调，则仅展示已提交的余弹。</summary>
        public int? ReadAmmoCapacity()
        {
            if (!IsAmount || Scene?.HasStatHook("OnModifierStatAmountMaxAdd") == true)
                return null;

            float modifier = Stats?.GetReadOnly("AmountMaxAdd") ?? 0;
            modifier = ApplyCardModifierStat("AmountMaxAdd", modifier);
            return float.IsFinite(modifier) ? CalculateAmmoCapacity(modifier) : null;
        }

        private int CalculateAmmoCapacity(float modifier) =>
            (int)Math.Clamp((long)BaseData.AmountMax + (int)modifier, 0, int.MaxValue);

        /// <summary>是否至少还有一发可用弹药。</summary>
        public bool HasAmount => IsAmount && CurrentAmount > 0;

        /// <summary>扣除至多指定发数；正数扣至零时发布一次本卡的弹药耗尽事件。</summary>
        public void ConsumeAmount(int num = 1)
        {
            if (num > 0 && HasAmount) CurrentAmount = Math.Max(0, CurrentAmount - num);
        }

        /// <summary>恢复至多指定发数，返回本次实际补充量。</summary>
        public int RefillAmount(int count)
        {
            if (!IsAmount || count <= 0) return 0;
            int current = Math.Max(0, CurrentAmount);
            int restored = Math.Min(count, Math.Max(0, GetAmountMax() - current));
            if (restored > 0) CurrentAmount = current + restored;
            return restored;
        }

        // ── 消耗与耗尽离场 ──

        /// <summary>本场开场时的消耗次数</summary>
        internal int InitialConsumeStack { get; private set; } = -1;

        /// <summary>当前局内剩余消耗次数，无消耗关键词时返回 -1。</summary>
        public int ConsumeStack
        {
            get => HasConsume ? GetStack() : -1;
            set
            {
                if (!HasConsume) return;
                var requested = Math.Clamp(value, 0, StackMax);
                if (requested < GetStack()) TryConsume(GetStack() - requested);
                else SetConsumeStack(requested);
            }
        }

        // 扣除与补回都按发生顺序记录，回放不能提前读取整场结算后的物品数量。
        private void SetConsumeStack(int value)
        {
            int before = GetStack();
            BaseData.Stack = value;
            if (IsItem) Scene?.RecordCardChange<int?>(this, nameof(BaseData.Stack), before, value);
        }

        /// <summary>本卡的消耗次数上限。</summary>
        public int StackMax => GetStackMax();

        /// <summary>是否具有消耗次数。</summary>
        public bool HasConsume => IsConsume && StackMax > 0;

        /// <summary>消耗一次并报告是否成功。</summary>
        public bool TryConsume() => TryConsume(1) == 1;

        /// <summary>扣除至多指定份数并广播实际扣量；本次从正数扣到零时再广播耗尽。</summary>
        public int TryConsume(int count)
        {
            if (!HasConsume || count <= 0 || GetStack() <= 0) return 0;
            var consumed = Math.Min(count, GetStack());
            SetConsumeStack(GetStack() - consumed);
            Scene?.MarkPresentationEffect();
            // 事件记录本次实际扣除，监听者后续再改变存量也不会改写这次事实。
            int remaining = GetStack();
            var scene = Scene;
            if (scene != null)
            {
                var ctx = CreateCtx();
                ctx.Set("Amount", consumed);
                ctx.Set("Stack", remaining);
                scene.TriggerEvent("OnConsumed", ctx);
                if (remaining == 0) scene.TriggerEvent("OnExhausted", ctx);
            }
            return consumed;
        }

        /// <summary>调整消耗次数，最多恢复到配置上限。</summary>
        public void AddConsume(int num = 1)
        {
            if (!HasConsume) return;
            ConsumeStack = (int)Math.Clamp((long)GetStack() + num, 0, StackMax);
        }
    }
}
