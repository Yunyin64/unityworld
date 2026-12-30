#nullable enable
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain;

public abstract partial class Stage
{
    private readonly List<StagePresentationEvent> presentationEvents = new();
    private PresentationScope? currentEffect;
    // 关闭录制不清空玩法队列。重新开启后，旧事件不再继承前一次录制的来源。
    private long discardedThroughEventId;
    private long presentationSequence;
    private long presentationIdentity;
    private PresentationOrigin? presentationOrigin;

    /// <summary>本场是否记录供客户端播放的局内结果。</summary>
    public bool PresentationRecordingEnabled { get; private set; }

    /// <summary>应在 PreStart 前启用；关闭即释放未消费事实，序号不倒退。</summary>
    public void EnablePresentationRecording(bool enabled)
    {
        PresentationRecordingEnabled = enabled;
        if (enabled) return;
        ClearPresentationEvents();
        discardedThroughEventId = LastEventId;
        observedBuffs = null;
        observedLimits = null;
        observedEquipment = null;
        presentationOrigin = null;
    }
    /// <summary>读取当前表现记录的快照，保留未消费的记录。</summary>
    public IReadOnlyList<StagePresentationEvent> ReadPresentationEvents() => Array.AsReadOnly(presentationEvents.ToArray());

    /// <summary>读取指定偏移之后的表现事实。观察者独立推进偏移，完整回放仍可读取。</summary>
    public IReadOnlyList<StagePresentationEvent> ReadPresentationEvents(int offset)
    {
        if (offset == presentationEvents.Count) return Array.Empty<StagePresentationEvent>();
        return presentationEvents.GetRange(offset, presentationEvents.Count - offset).AsReadOnly();
    }

    /// <summary>取走自上次消费以来的所有表现记录，供客户端构建本帧。</summary>
    public IReadOnlyList<StagePresentationEvent> DrainPresentationEvents()
    {
        var copy = ReadPresentationEvents();
        presentationEvents.Clear();
        return copy;
    }

    /// <summary>丢弃尚未消费的表现记录。</summary>
    public void ClearPresentationEvents() => presentationEvents.Clear();

    private long? NextPresentationIdentity() => PresentationRecordingEnabled ? ++presentationIdentity : null;
    /// <summary>复制回放数据为只读列表</summary>
    internal static IReadOnlyList<T> PresentationCopy<T>(IEnumerable<T> values) => Array.AsReadOnly(values.ToArray());
    /// <summary>记录卡牌状态和当前占格为回放快照</summary>
    private static StagePresentationCard PresentationCard(StageCard card)
    {
        // 召回会移除摆放。只能在事件发生时读一次局内朝向，不能从占格反推对称卡的正反。
        var pack = card.Owner?.Backpack;
        var rotation = pack?.GetCardRotation(card.Id);
        var equipmentId = card.Owner?.GetStageEquipmentId(card);
        var shape = card.BaseData.Shape;
        if (rotation is { } angle) shape = BackpackCoordinates.Rotate(shape, shape, angle);
        return new(card.Id, card.DefineId, card.DisplayName ?? card.DefineId, card.GetSize(), PresentationCopy(card.GetKeywords()),
            PresentationCopy(card.GetManaCost().OrderBy(p => p.Key.ToString()).Select(p => new PresentationManaCost(p.Key.ToString(), p.Value))),
            PresentationCopy(card.AssignedElements.Select(e => e.ToString())),
            PresentationCopy((pack?.GetCardCells(card.Id) ?? []).Select(c => new PresentationCell(c.X, c.Y))),
            PresentationCopy(shape.Select(c => new PresentationCell(c.X, c.Y))))
        {
            Center = pack?.GetCardPosition(card.Id) is { } p ? new(p.X - 1, p.Y - 1) : null,
            Rotation = rotation,
            Phase = card.Phase, IsFrozen = card.IsFrozen, UseCount = card.UseCount, ApplyCount = card.ApplyCount,
            Description = CardDefineMgr.Instance?.Get(card.DefineId)?.Desc,
            EquipmentId = equipmentId,
            Equipment = equipmentId is int id ? card.Owner!.ReadPresentationEquipment(id) : null,
            IsEquipped = pack?.IsEquipped(card.Id) == true,
            IsVital = card.IsVitalCard(),
            AmmoRemaining = card.CurrentAmount >= 0 ? card.CurrentAmount : null,
            AmmoCapacity = card.ReadAmmoCapacity(),
            Stack = card.IsItem ? card.GetStack() : 0,
            GongFaPoints = card.GongFaPoints,
            GongFaStats = card.GongFaStatModifiers is { Count: > 0 } modifiers ? modifiers : null
        };
    }
    // 延迟伤害沿用出招时的动作与拼点编号，只继承当前的直接前因。
    internal PresentationOrigin? CapturePresentationOrigin(ContestData? attack = null)
    {
        if (!PresentationRecordingEnabled) return null;
        return attack == null ? presentationOrigin :
            new(attack.PresentationActionId, null, attack.PresentationContestId, null, presentationOrigin?.CauseSequence);
    }

    /// <summary>当前玩法通知关联的事实，供观察器对齐战报。</summary>
    public long? PresentationCause => CapturePresentationOrigin()?.CauseSequence;

    private IDisposable? EnterQueuedPresentationOrigin(long eventId, PresentationOrigin? origin) =>
        EnterPresentationOrigin(eventId > discardedThroughEventId ? origin : null);

    /// <summary>切换当前回放来源，退出作用域时恢复</summary>
    internal IDisposable? EnterPresentationOrigin(PresentationOrigin? origin)
    {
        if (!PresentationRecordingEnabled) return null;
        var previous = presentationOrigin;
        // 即使是无来源的系统伤害，也要把本次命中传给它产生的恢复、响应和延迟伤口。
        presentationOrigin = origin ?? new(null, null, null, null);
        return new ScopeExit(() => presentationOrigin = previous);
    }

    private void RecordPresentation(StagePresentationKind kind, StageNpc npc, StageCard? card = null,
        PresentationOrigin? origin = null, ManaAssignedPresentation? mana = null, CardUsedPresentation? used = null,
        PendingPresentation? pending = null, ContestPresentation? contest = null, DamagePresentation? damage = null,
        CardAddedPresentation? added = null, CardAppliedPresentation? applied = null, PresentationManaCell? removed = null,
        StagePresentationCard? cardSnapshot = null, int cultivationGain = 0, int manaDrawMp = 0,
        StageStateChange? change = null)
    {
        if (!PresentationRecordingEnabled) return;
        origin ??= CapturePresentationOrigin();
        presentationEvents.Add(new StagePresentationEvent(CurrentTick, ++presentationSequence, CurrentTick == 0,
            kind, npc.Id, cardSnapshot ?? (card == null ? null : PresentationCard(card)), origin?.ActionId, origin?.ParentActionId,
            origin?.ContestId, origin?.EffectId, mana, used, pending, contest, damage, added, applied, removed,
            cultivationGain, manaDrawMp)
        {
            CauseSequence = origin?.CauseSequence,
            Changes = change == null ? Array.Empty<StageStateChange>() : Array.AsReadOnly(new[] { change })
        });
        // 只推进当前操作。退出作用域时恢复父操作，独立角色之间不会互相等待。
        if (presentationOrigin != null)
            presentationOrigin = presentationOrigin with { CauseSequence = presentationSequence };
    }

    /// <summary>动作实际提交后标记生效，返回当前执行效果的卡。被动响应时它可能与事件来源卡不同。</summary>
    internal StageCard? MarkPresentationEffect()
    {
        if (!PresentationRecordingEnabled || currentEffect == null) return null;
        currentEffect.Committed = true;
        return currentEffect.Card;
    }

    /// <summary>开启卡牌效果的回放作用域，合并同一卡的嵌套调用</summary>
    internal PresentationScope? BeginPresentationEffect(StageCard card, string origin, bool active = false)
    {
        if (!PresentationRecordingEnabled) return null;
        // Apply 内同一卡自身/关键词调用归入本次生效；嵌套另一张卡独立归属。
        if (currentEffect is { Active: true } && currentEffect.Card == card) return null;
        var parent = presentationOrigin;
        currentEffect = new PresentationScope(this, card, origin, active, parent);
        presentationOrigin = new(active ? card.PresentationActionId : parent?.ActionId, parent?.ActionId,
            parent?.ContestId ?? (active ? card.PresentationContestId : null), ++presentationIdentity, parent?.CauseSequence);
        return currentEffect;
    }

    internal sealed class PresentationScope(Stage scene, StageCard card, string label, bool active, PresentationOrigin? parent) : IDisposable
    {
        private readonly PresentationScope? previous = scene.currentEffect;
        internal StageCard Card { get; } = card;
        internal bool Active { get; } = active;
        internal bool Committed;
        private bool completed;

        internal void Complete() => completed = true;
        /// <summary>退出效果作用域并记录满足条件的生效事件</summary>
        public void Dispose()
        {
            scene.currentEffect = previous;
            if (completed && (Active || Committed))
                scene.RecordPresentation(StagePresentationKind.CardApplied, Card.Owner, Card,
                    applied: new(label, !Active || !Card.HasActiveAbility));
            scene.presentationOrigin = parent;
        }
    }

    // 用卡提交时分配动作编号。响应继承父动作、拼点和直接前因。
    internal IDisposable? EnterCardUse(StageCard card)
    {
        card.PresentationActionId = NextPresentationIdentity();
        card.PresentationContestId = null;
        if (!PresentationRecordingEnabled) return null;
        var parent = presentationOrigin;
        return EnterPresentationOrigin(new(card.PresentationActionId, parent?.ActionId, parent?.ContestId, null, parent?.CauseSequence));
    }

    internal void RecordCardUsed(StageCard card, IReadOnlyList<ElementType> paidMana)
    {
        // 用卡时已留存实付元素，提交钩子可能重新充能，不能从当前卡面反推付款。
        if (CaptureCharge(paidMana) is { } paid)
            RecordPresentation(StagePresentationKind.CardUsed, card.Owner, card, used: new(paid, Array.Empty<string>()));
    }

    internal void RecordPending(ContestData data, bool entered, string reason)
    {
        if (!PresentationRecordingEnabled) return;
        RecordPresentation(StagePresentationKind.PendingChanged, data.OwnerNpc, data.SourceCard,
            new PresentationOrigin(data.PresentationActionId, null, data.PresentationContestId, null),
            pending: new PendingPresentation(entered, reason, data.ContestType.ToString(), data.Element.ToString(), data.FinalValue));
    }

    // 未配对时沿用原动作。配对时先让两张来源卡共用编号，修正和后续生效都归入这次对拼。
    internal IDisposable? EnterContest(ContestData first, ContestData? second = null)
    {
        if (second == null)
            return PresentationRecordingEnabled ? EnterPresentationOrigin(new(first.PresentationActionId, null, null, null)) : null;
        var id = NextPresentationIdentity();
        first.PresentationContestId = second.PresentationContestId = id;
        first.SourceCard.PresentationContestId = second.SourceCard.PresentationContestId = id;
        return PresentationRecordingEnabled ? EnterPresentationOrigin(new(null, null, id, null)) : null;
    }

    internal void RecordContest(ContestData first, ContestData second, int comparison, int overflow)
    {
        if (!PresentationRecordingEnabled) return;
        static ContestSidePresentation Side(ContestData data) => new(data.OwnerNpc.Id,
            PresentationCard(data.SourceCard), data.PresentationActionId,
            data.ContestType.ToString(), data.Element.ToString(), data.FinalValue);
        var left = Side(first);
        var right = Side(second);
        RecordPresentation(StagePresentationKind.ContestResolved, first.OwnerNpc, cardSnapshot: left.Card,
            contest: new ContestPresentation(left, right, comparison == 0 ? null : comparison > 0 ? left.NpcId : right.NpcId, overflow));
    }
}
