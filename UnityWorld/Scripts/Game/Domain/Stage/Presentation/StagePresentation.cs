#nullable enable
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain;

public abstract partial class Stage
{
    /// <summary>按顺序保存的局内回放事件</summary>
    private readonly List<StagePresentationEvent> presentationEvents = new();
    /// <summary>嵌套效果回放作用域栈</summary>
    private readonly Stack<PresentationScope> presentationScopes = new();
    // 玩法事件稍后才派发，借事件 Id 找回产生它的动作。清理表现时可单独释放这些关联。
    /// <summary>按玩法事件编号缓存的回放来源</summary>
    private readonly Dictionary<long, PresentationOrigin> queuedPresentationOrigins = new();
    /// <summary>回放事件顺序计数器</summary>
    private long presentationSequence;
    /// <summary>回放关联编号计数器</summary>
    private long presentationIdentity;
    /// <summary>当前继承的回放来源</summary>
    private PresentationOrigin? presentationOrigin;

    /// <summary>本场是否记录供客户端播放的局内结果。</summary>
    public bool PresentationRecordingEnabled { get; private set; }

    /// <summary>应在 PreStart 前启用；关闭即释放未消费事实，序号不倒退。</summary>
    public void EnablePresentationRecording(bool enabled)
    {
        PresentationRecordingEnabled = enabled;
        if (!enabled) ClearPresentationEvents();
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

    /// <summary>开启回放时分配下一关联编号</summary>
    internal long? NextPresentationIdentity() => PresentationRecordingEnabled ? ++presentationIdentity : null;
    /// <summary>复制回放数据为只读列表</summary>
    internal static IReadOnlyList<T> PresentationCopy<T>(IEnumerable<T> values) => Array.AsReadOnly(values.ToArray());
    /// <summary>记录卡牌状态和当前占格为回放快照</summary>
    internal static StagePresentationCard PresentationCard(StageCard card)
    {
        // 召回会移除摆放。只能在事件发生时读一次局内朝向，不能从占格反推对称卡的正反。
        var pack = card.Owner?.Backpack;
        var rotation = pack?.GetCardRotation(card.Id);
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
            Phase = card.Phase,
            Description = CardDefineMgr.Instance?.Get(card.DefineId)?.Desc,
            AmmoRemaining = card.CurrentAmount >= 0 ? card.CurrentAmount : null,
            AmmoCapacity = card.ReadAmmoCapacity()
        };
    }
    /// <summary>读取当前效果作用域或继承的回放来源</summary>
    internal PresentationOrigin? CapturePresentationOrigin() => !PresentationRecordingEnabled ? null :
        presentationScopes.TryPeek(out var scope) ? scope.Origin : presentationOrigin;

    /// <summary>为待派发事件缓存触发时的回放来源</summary>
    private void CaptureQueuedPresentationOrigin(long eventId)
    {
        var origin = CapturePresentationOrigin();
        if (origin != null) queuedPresentationOrigins.Add(eventId, origin);
    }

    /// <summary>取出事件缓存的来源并进入相应回放上下文</summary>
    private IDisposable EnterQueuedPresentationOrigin(long eventId)
    {
        queuedPresentationOrigins.Remove(eventId, out var origin);
        return EnterPresentationOrigin(origin);
    }

    /// <summary>切换当前回放来源，退出作用域时恢复</summary>
    internal IDisposable EnterPresentationOrigin(PresentationOrigin? origin)
    {
        var previous = presentationOrigin;
        presentationOrigin = origin;
        return new RestoreScope(() => presentationOrigin = previous);
    }

    /// <summary>生成带序号及来源关联的回放事件</summary>
    internal void RecordPresentation(StagePresentationKind kind, StageNpc npc, StageCard? card = null,
        PresentationOrigin? origin = null, ManaAssignedPresentation? mana = null, CardUsedPresentation? used = null,
        PendingPresentation? pending = null, ContestPresentation? contest = null, DamagePresentation? damage = null,
        CardAddedPresentation? added = null, CardAppliedPresentation? applied = null, PresentationManaCell? removed = null,
        StagePresentationCard? cardSnapshot = null, int cultivationGain = 0, int manaDrawMp = 0)
    {
        if (!PresentationRecordingEnabled) return;
        origin ??= CapturePresentationOrigin();
        presentationEvents.Add(new StagePresentationEvent(CurrentTick, ++presentationSequence, CurrentTick == 0,
            kind, npc.Id, cardSnapshot ?? (card == null ? null : PresentationCard(card)), origin?.ActionId, origin?.ParentActionId,
            origin?.ContestId, origin?.EffectId, mana, used, pending, contest, damage, added, applied, removed,
            cultivationGain, manaDrawMp));
    }

    /// <summary>动作实际提交后标记生效，返回当前执行效果的卡。被动响应时它可能与事件来源卡不同。</summary>
    internal StageCard? MarkPresentationEffect()
    {
        if (!PresentationRecordingEnabled || !presentationScopes.TryPeek(out var scope)) return null;
        scope.Committed = true;
        return scope.Card;
    }

    /// <summary>开启卡牌效果的回放作用域，合并同一卡的嵌套调用</summary>
    internal PresentationScope? BeginPresentationEffect(StageCard card, string origin, bool active = false)
    {
        if (!PresentationRecordingEnabled) return null;
        // Apply 内同一卡自身/关键词调用归入本次生效；嵌套另一张卡独立归属。
        if (presentationScopes.TryPeek(out var current) && current.Card == card && current.Active) return null;
        var parent = CapturePresentationOrigin();
        var relation = new PresentationOrigin(active ? card.PresentationActionId : parent?.ActionId,
            parent?.ActionId, parent?.ContestId ?? (active ? card.PresentationContestId : null), NextPresentationIdentity());
        var scope = new PresentationScope(this, card, origin, active, relation);
        presentationScopes.Push(scope);
        return scope;
    }

    internal sealed class PresentationScope : IDisposable
    {
        /// <summary>该效果所属的场景</summary>
        private readonly Stage recordingStage;
        /// <summary>正在生效的卡牌</summary>
        internal StageCard Card { get; }
        /// <summary>效果的回放关联编号</summary>
        internal PresentationOrigin Origin { get; }
        /// <summary>是否处于主动卡效果内</summary>
        internal bool Active { get; }
        /// <summary>效果是否已提交实际变化</summary>
        internal bool Committed { get; set; }
        /// <summary>记录效果来源的标签</summary>
        private readonly string effectLabel;
        /// <summary>效果流程是否已执行完成</summary>
        private bool completed;
        /// <summary>保存卡牌效果的回放来源和关联信息</summary>
        internal PresentationScope(Stage scene, StageCard card, string label, bool active, PresentationOrigin origin)
        { recordingStage = scene; Card = card; effectLabel = label; Active = active; Origin = origin; }
        /// <summary>标记卡牌效果已执行完成</summary>
        internal void Complete() => completed = true;
        /// <summary>退出效果作用域并记录满足条件的生效事件</summary>
        public void Dispose()
        {
            recordingStage.presentationScopes.Pop();
            if (completed && (Active || Committed))
                recordingStage.RecordPresentation(StagePresentationKind.CardApplied, Card.Owner, Card, Origin,
                    applied: new CardAppliedPresentation(effectLabel, !Active || !Card.HasActiveAbility));
        }
    }
    /// <summary>离开一次结算时恢复进入前的来源。</summary>
    private sealed class RestoreScope(Action restore) : IDisposable
    {
        /// <summary>恢复上一个来源。</summary>
        public void Dispose() => restore();
    }
}
