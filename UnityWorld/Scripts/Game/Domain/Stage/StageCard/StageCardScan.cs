using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    public partial class StageCard
    {
        /// <summary>本次用卡的回放动作编号</summary>
        internal long? PresentationActionId { get; set; }
        /// <summary>本次用卡的回放拼点编号</summary>
        internal long? PresentationContestId { get; set; }

        /// <summary>处理卡牌扫描末格，尝试发动或通知未能发动</summary>
        internal void ResolveScanEnd(ref bool contestUsed)
        {
            // 充能可以在同一 Tick 扫多批。上次已结算的卡按实际蓄灵进入下一次扫描。
            ReLoad();
            var wasFrozen = IsFrozen;
            if (!wasFrozen && !(StartsContest && contestUsed) && HasScanOpportunity && CanUseNow()
                && CallMainKeyword("CanCommitScan", CreateCtx()) is true)
            {
                // 只有扫描出招占用机会，事件发动既不读取也不改动本批标记。
                if (StartsContest) contestUsed = true;
                CommitUse(null);
                return;
            }

            // 拼点机会已用、缺灵或冻结也算一次真实末格。主词先处理失败，再解冻。
            CallMainKeyword("OnScanEnd", CreateCtx(), false);
            if (wasFrozen) ConsumeFreezeAtScanEnd();
        }

        private bool CanUseNow() => !Scene.IsFinished && Owner.IsActive && HasFieldPlacement &&
            !Scene.IsActivating(this) && HasActivationResources();

        // 入队时已错过的事件，不能因为排队期间解冻或重新蓄满而获得资格。
        private long readyAfterEvent;

        private void TryUseOnEvent(APIContext original, APIContext current)
        {
            if (current.EventId <= readyAfterEvent || IsFrozen || current.ActivationPath.Contains(Id) || !CanUseNow()) return;
            var trigger = original.CopyForActivation(current);
            if (CallMainKeyword("CanCommitEvent", trigger) is true) CommitUse(trigger);
        }

        /// <summary>扫描和事件共用的支付、回放和一次用卡提交。</summary>
        private void CommitUse(APIContext trigger)
        {
            Scene.ThrowIfEventAborted();
            var paidMana = AssignedElements.ToArray();
            ClearAssignedMana();
            UseCount++;
            using var action = Scene.EnterCardUse(this);
            using var activation = Scene.BeginActivation(this);
            CallMainKeyword(trigger == null ? "OnScanCommitted" : "OnEventCommitted", trigger);
            Log(trigger == null ? "末格扫描提交发动" : $"事件 {trigger.EventName} #{trigger.EventId} 触发用卡");
            Scene.RecordCardUsed(this, paidMana);
            Use(paidMana, trigger);
        }
    }
}
