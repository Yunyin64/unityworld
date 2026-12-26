using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    public partial class StageCard
    {
        /// <summary>本次用卡的回放动作编号</summary>
        internal long? PresentationActionId { get; private set; }
        /// <summary>本次用卡的回放拼点编号</summary>
        internal long? PresentationContestId { get; set; }

        /// <summary>处理卡牌扫描末格，尝试发动或通知未能发动</summary>
        internal void ResolveScanEnd(ref bool contestUsed)
        {
            // 充能可以在同一 Tick 扫多批。上次已结算的卡按实际蓄灵进入下一次扫描。
            ReLoad();
            var wasFrozen = IsFrozen;
            if (!wasFrozen && !(StartsContest && contestUsed) && CanUseAtScanEnd())
            {
                CommitScanUse(ref contestUsed);
                return;
            }

            // 拼点机会已用、缺灵或冻结也算一次真实末格。主词先处理失败，再解冻。
            CallMainKeyword("OnScanEnd", CreateCtx(), false);
            if (wasFrozen) ConsumeFreezeAtScanEnd();
        }

        /// <summary>检查场景、蓄灵和主词是否允许末格发动。</summary>
        private bool CanUseAtScanEnd()
        {
            if (Scene.IsFinished || !Owner.IsActive || Scene.IsActivating(this) || !HasActivationResources()) return false;
            return CallMainKeyword("CanCommitScan", CreateCtx()) is true;
        }

        /// <summary>支付灵元并提交用卡，只有拼点牌占用本批拼点机会。</summary>
        private void CommitScanUse(ref bool contestUsed)
        {
            Scene.ThrowIfEventAborted();
            var paidMana = AssignedElements.ToArray();
            var resourcesBefore = Scene.PresentationRecordingEnabled
                ? Stage.PresentationCopy(paidMana.Select(e => e.ToString())) : null;
            // 资格通过后、回调前占用机会。后续非拼点牌发动时不能清掉已占用的机会。
            if (StartsContest) contestUsed = true;
            ClearAssignedMana();
            UseCount++;
            var parentOrigin = Scene.CapturePresentationOrigin();
            PresentationActionId = Scene.NextPresentationIdentity();
            PresentationContestId = null;
            using var presentationOrigin = Scene.EnterPresentationOrigin(new PresentationOrigin(PresentationActionId,
                parentOrigin?.ActionId, parentOrigin?.ContestId, null));
            using var activation = Scene.BeginActivation(this);
            CallMainKeyword("OnScanCommitted");
            Log("末格扫描提交发动");
            if (resourcesBefore != null)
                Scene.RecordPresentation(StagePresentationKind.CardUsed, Owner, this,
                    origin: new PresentationOrigin(PresentationActionId, parentOrigin?.ActionId, parentOrigin?.ContestId, null),
                    used: new CardUsedPresentation(resourcesBefore, Array.AsReadOnly(Array.Empty<string>())));
            Use(paidMana);
        }
    }
}
