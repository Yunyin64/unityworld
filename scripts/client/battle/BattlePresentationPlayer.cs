using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace Xianxia.Client.Battle;

/// <summary>本次交手的事实、实际双方和对应的伤害。</summary>
internal sealed class DuelExchange(StagePresentationEvent fact)
{
    internal StagePresentationEvent Fact { get; } = fact;
    internal int LeftNpcId => Fact.Contest?.Left.NpcId ?? Fact.Damage!.SourceNpcId!.Value;
    internal int RightNpcId => Fact.Contest?.Right.NpcId ?? Fact.Damage!.TargetNpcId;
    internal bool Involves(int npcId) => npcId == LeftNpcId || npcId == RightNpcId;
    internal int? StrikePoints { get; init; }
    internal DamagePresentation? ContestImpact { get; set; }
    internal int? ContestInjuryTarget => ContestImpact is { HpDamage: > 0 } hit ? hit.TargetNpcId : null;

    internal static ContestSidePresentation? Winner(ContestPresentation? contest) =>
        contest?.WinnerNpcId is int winner ? (winner == contest.Left.NpcId ? contest.Left : contest.Right) : null;
}

/// <summary>客户端时间线中的一次表现；Progress 只由显示时间推进。</summary>
public sealed class PresentationCue
{
    public StagePresentationEvent Event { get; }
    public BattleSnapshot BeforeSnapshot { get; }
    public BattleSnapshot AfterSnapshot { get; }
    // 入包时锁定一份当时的卡面，终态可能已经召回、转向或离场。
    internal CardSnapshot? AddedCard { get; }
    public double Duration { get; }
    public int Generation { get; }
    public float Progress { get; internal set; }
    internal double Start { get; }
    internal bool Started { get; set; }
    internal bool Applied { get; set; }
    internal int? DepartureId => BattlePresentationPlayer.Departure(Event);
    internal double ApplyTime => Exchange != null ? ContactTime :
        DepartureId.HasValue || Event.CardAdded != null || Event.ManaAssigned != null || Event.CardUsed != null ? End :
        BattlePresentationPlayer.IsCast(Event) ? Start + Duration * BattlePresentationPlayer.CastRelease : Start;
    internal bool Completed { get; set; }
    internal DuelExchange? Exchange { get; init; }
    internal bool IsCloseUp { get; init; }
    internal BattleStageMove? Motion { get; private set; }
    internal DuelExchange? PreviousExchange { get; init; }
    internal bool StartsOnStage => PreviousExchange != null;
    internal bool ContinuesOnStage { get; set; }
    internal double End => Start + Duration;
    internal bool IsHoldingApproach { get; private set; }
    internal bool IsHoldingImpact { get; private set; }
    internal float ContactProgress => Event.Contest != null ? BattlePresentationPlayer.ContestContact : BattlePresentationPlayer.StrikeContact;
    internal float ApproachProgress => ContactProgress - .15f;
    internal float ImpactProgress => ContactProgress + .012f;
    internal double MotionDuration => Exchange == null ? Duration : Duration -
        recoveryExtension - BattlePresentationPlayer.ApproachHoldSeconds - BattlePresentationPlayer.ImpactHoldSeconds;
    private const double AttackTimeScale = .62;
    private readonly double recoveryExtension;
    private float adjustedAt;
    private Vector2 firstAdjustment, secondAdjustment;

    internal PresentationCue(StagePresentationEvent fact, BattleSnapshot before, BattleSnapshot after,
        double start, double duration, double recoveryExtension, int generation)
    {
        Event = fact;
        BeforeSnapshot = before;
        AfterSnapshot = after;
        if (fact.CardAdded != null && fact.Card is { Cells.Count: > 0 } card)
            AddedCard = BattlePresentationState.Copy(card, after.Participants.Single(n => n.Id == fact.NpcId).Backpack.MainCardId);
        Start = start;
        Duration = duration + recoveryExtension;
        this.recoveryExtension = recoveryExtension;
        Generation = generation;
    }

    internal double ContactTime => Start + MotionDuration *
        (ApproachProgress + (ContactProgress - ApproachProgress) * AttackTimeScale) + BattlePresentationPlayer.ApproachHoldSeconds;

    /// <summary>前一场落地改变边界时，从当前脚点连续收步。</summary>
    internal void SetMotion(BattleStageMove? motion)
    {
        if (motion == Motion) return;
        var first = motion == null ? null : FootAt(motion.First.NpcId);
        var second = motion == null ? null : FootAt(motion.Second.NpcId);
        Motion = motion;
        adjustedAt = Progress;
        firstAdjustment = first.HasValue ? first.Value - motion!.First.Sample(Progress, ContactProgress) : Vector2.Zero;
        secondAdjustment = second.HasValue ? second.Value - motion!.Second.Sample(Progress, ContactProgress) : Vector2.Zero;
    }

    internal Vector2? FootAt(int npcId)
    {
        if (Motion is not { } motion) return null;
        float remaining = (1 - Progress) / Math.Max(1 - adjustedAt, .0001f);
        if (motion.First.NpcId == npcId) return motion.First.Sample(Progress, ContactProgress) + firstAdjustment * remaining;
        if (motion.Second.NpcId == npcId) return motion.Second.Sample(Progress, ContactProgress) + secondAdjustment * remaining;
        return null;
    }

    internal void Sample(double time)
    {
        IsHoldingApproach = IsHoldingImpact = false;
        double local = Math.Clamp(time - Start, 0, Duration);
        if (Exchange == null)
        {
            Progress = (float)(local / Math.Max(Duration, 1e-9));
            return;
        }

        // 两个停顿在镜头总时长内。加速贴身出手那一段，余下的时间交给收招。
        double approach = MotionDuration * ApproachProgress;
        double attack = MotionDuration * (ImpactProgress - ApproachProgress) * AttackTimeScale;
        double attackStart = approach + BattlePresentationPlayer.ApproachHoldSeconds;
        double impact = attackStart + attack;
        double recovery = impact + BattlePresentationPlayer.ImpactHoldSeconds;
        IsHoldingApproach = local >= approach && local < attackStart;
        IsHoldingImpact = local >= impact && local < recovery;
        if (local < approach) Progress = (float)(local / MotionDuration);
        else if (IsHoldingApproach) Progress = ApproachProgress;
        else if (local < impact) Progress = (float)(ApproachProgress + (local - attackStart) / (MotionDuration * AttackTimeScale));
        else if (IsHoldingImpact) Progress = ImpactProgress;
        else Progress = (float)(ImpactProgress + (1 - ImpactProgress) * (local - recovery) / (Duration - recovery));
    }
}

/// <summary>跨 Tick 的显示时间线；仅短位移/资源过渡占用对象，文字淡出不阻塞后续动作。</summary>
public sealed class BattlePresentationPlayer
{
    internal const float CastRelease = .42f;
    internal const float ContestContact = .52f;
    internal const float StrikeContact = .34f;
    internal const double ApproachHoldSeconds = .105;
    internal const double ImpactHoldSeconds = .090;
    internal const double PendingFlightSeconds = .32;
    private readonly Dictionary<int, BattlePresentationFrame> _frames = new();
    private readonly List<PresentationCue> _timeline = new();
    private readonly List<PresentationCue> _active = new();
    private readonly Dictionary<string, double> _ready = new();
    private readonly HashSet<string> _retiredSessions = new(StringComparer.Ordinal);
    private BattleSnapshot _latest = BattleSnapshot.Empty;
    private string? _session;
    private int _lastTick = -1;
    private long _lastSequence;
    private double _elapsed;
    private readonly Queue<(int Tick, double Time, int[] Active)> rosterChanges = new();
    private readonly HashSet<int> animatedDepartures = new();
    private readonly List<BattleRecord> visibleRecords = new();
    private bool animationsEnabled = true;
    public BattleSnapshot DisplaySnapshot { get; private set; } = BattleSnapshot.Empty;
    public IReadOnlyList<PresentationCue> ActiveCues { get; }
    public bool IsIdle => _timeline.Count == 0;
    public bool AnimationsEnabled
    {
        get => animationsEnabled;
        set
        {
            animationsEnabled = value;
            if (!value && _timeline.Count > 0)
            {
                SettleFootwork();
                ClearPlayback();
                DisplaySnapshot = _latest;
                SnapshotSettled?.Invoke(_latest);
            }
        }
    }
    public int MaxQueuedEvents { get; set; } = 2048;
    public int MaxQueuedFrames { get; set; } = 2048;
    public int Generation { get; private set; }
    public string? Diagnostic { get; private set; }
    public long StartedCueCount { get; private set; }
    public long CompletedCueCount { get; private set; }
    internal BattleStageFootwork? Footwork { get; private set; }
    internal double PresentationSeconds => _elapsed;
    // 含已排队、尚在等待待发卡飞入的特写。只看当前镜头会让下一批提前结算。
    internal bool HasPendingCloseUp => _timeline.Any(cue => cue.IsCloseUp && !cue.Completed);
    internal bool IsHoldingApproach => _active.Any(cue => cue.IsCloseUp && cue.IsHoldingApproach);
    internal bool IsHoldingImpact => _active.Any(cue => cue.IsCloseUp && cue.IsHoldingImpact);
    internal bool IsDeparturePending(int npcId) =>
        _timeline.Any(cue => !cue.Completed && cue.DepartureId == npcId);
    internal bool HasDeparted(int npcId) => animatedDepartures.Contains(npcId);
    public event Action<PresentationCue>? CueStarted;
    /// <summary>对应值已提交，在大步更新跨过多次命中时也逐次触发。</summary>
    public event Action<PresentationCue>? CueApplied;
    public event Action<PresentationCue>? CueCompleted;
    /// <summary>该批局部动画已完成；允许跨 Tick 完成，不会用此旧快照回写当前显示。</summary>
    public event Action<BattleSnapshot>? SnapshotSettled;
    public BattlePresentationPlayer() => ActiveCues = _active.AsReadOnly();

    public void Reset()
    {
        if (_session != null) _retiredSessions.Add(_session);
        ClearPlayback();
        Footwork = null;
        visibleRecords.Clear();
        _session = null; _lastTick = -1; _lastSequence = 0;
        Diagnostic = null; _latest = DisplaySnapshot = BattleSnapshot.Empty;
    }
    public void Cancel() => Reset();

    // 只有正式回放可以重读自己持有的开场帧。旧观察窗口的帧仍然被排除。
    internal void ReplayFrom(BattlePresentationFrame opening, double speed)
    {
        Reset();
        _retiredSessions.Remove(opening.SessionId);
        Submit(opening, speed);
    }

    internal void SkipTo(BattlePresentationFrame final)
    {
        Reset();
        _lastTick = final.Tick;
        _lastSequence = final.LastSequence;
        DisplaySnapshot = _latest = final.Snapshot;
    }

    // 只释放连续前缀。不用战报文字反推命中，未关联行等待同一步收尾，文字淡出不占用进度。
    internal IReadOnlyList<BattleRecord> Reveal(IReadOnlyList<BattleRecord> records)
    {
        while (visibleRecords.Count < records.Count)
        {
            var record = records[visibleRecords.Count];
            if (record.Tick > _lastTick) break;
            if (record.PresentationSequence is long sequence)
            {
                if (sequence > _lastSequence || _timeline.Any(c => c.Event.Sequence == sequence && !c.Applied)) break;
            }
            else if (_timeline.Any(c => c.Event.Tick <= record.Tick && (!c.Applied || c.Exchange != null && !c.Completed))) break;
            visibleRecords.Add(record);
        }
        return visibleRecords;
    }

    private void ClearPlayback()
    {
        Generation++; _frames.Clear(); _timeline.Clear(); _active.Clear(); _ready.Clear();
        rosterChanges.Clear();
        _elapsed = 0;
        animatedDepartures.Clear();
    }

    /// <summary>新 Tick 只推进扫描时钟。交手、效果及离场各自等待依赖。</summary>
    public void Submit(BattlePresentationFrame frame) => Submit(frame, 1);

    // 镜头类型在收到本 Tick 时确定。中途换倍率只调整播放速度，不切断当前动作。
    internal void Submit(BattlePresentationFrame frame, double playbackSpeed)
    {
        if (frame.SessionId != _session)
        {
            if (!frame.IsInitialization || frame.Tick != 0 || _retiredSessions.Contains(frame.SessionId)) return;
            Reset(); _session = frame.SessionId;
        }
        if (frame.Tick <= _lastTick) return;
        if (frame.SchemaVersion != BattlePresentationFrame.CurrentSchemaVersion)
        { Recover(frame, "表现帧版本不符，请使用当前版本重新录制。仅显示完整快照。"); return; }
        if (frame.Tick != _lastTick + 1 || frame.Snapshot.Tick != frame.Tick)
        { Recover(frame, "表现批次缺失或 Tick 不一致，已对齐完整快照。"); return; }
        long sequence = _lastSequence;
        foreach (var fact in frame.Events)
        {
            if (fact.Tick != frame.Tick || fact.Sequence != ++sequence || fact.CauseSequence is long cause && (cause < 1 || cause >= sequence))
            { Recover(frame, "表现事件序号不连续，已对齐完整快照。"); return; }
        }
        if (frame.LastSequence != sequence || (frame.Events.Count > 0 && frame.FirstSequence != frame.Events[0].Sequence))
        { Recover(frame, "表现批次序号范围无效，已对齐完整快照。"); return; }
        _lastTick = frame.Tick; _lastSequence = sequence;
        var before = DisplaySnapshot;
        var previous = _latest;
        _latest = frame.Snapshot;
        // 开场盘面直接就位，只播补灵实扣和修为收益的飘字。
        StagePresentationEvent[]? openingText = null;
        if (frame.IsInitialization)
        {
            InitializeFootwork(frame.Snapshot);
            before = previous = DisplaySnapshot = _latest;
            openingText = frame.Events.Where(e => e.CultivationGain > 0 || e.ManaDrawMp > 0).ToArray();
        }
        if (!AnimationsEnabled || openingText is { Length: 0 })
        {
            if (!frame.IsInitialization) SettleFootwork(frame);
            DisplaySnapshot = _latest;
            SnapshotSettled?.Invoke(_latest);
            return;
        }
        if (_timeline.Count + frame.Events.Count > MaxQueuedEvents ||
            (frame.Events.Count > 0 && _frames.Count + 1 > MaxQueuedFrames))
        {
            Recover(frame, "已跳过部分动画：表现积压超限，已对齐完整快照。", replayFrame: true);
            return;
        }
        if (frame.Events.Count > 0) _frames.Add(frame.Tick, frame);
        var mainPlayerId = frame.Snapshot.MainPlayerId ??
            frame.Snapshot.Participants.FirstOrDefault(n => n.Team == "TeamA")?.Id ?? frame.Snapshot.Participants.FirstOrDefault()?.Id;
        var lastExchange = _timeline.LastOrDefault(c => c.Exchange != null && !c.Completed);
        DisplaySnapshot = BattlePresentationState.AdvanceClock(DisplaySnapshot, _latest);
        foreach (var fact in openingText ?? PlaybackOrder(frame))
        {
            double start = Math.Max(_elapsed, WaitKeys(fact).Select(k => _ready.GetValueOrDefault(k)).DefaultIfEmpty(0).Max());
            bool isExchange = IsExchange(fact);
            var ids = isExchange ? Actors(fact) : default;
            bool closeUp = ShouldCloseUp(fact, mainPlayerId, playbackSpeed);
            var previousShot = isExchange ? _timeline.LastOrDefault(c => !c.Completed && c.Exchange is { } previousExchange &&
                previousExchange.Involves(ids.First) && previousExchange.Involves(ids.Second)) : null;
            bool continues = previousShot != null && previousShot.IsCloseUp == closeUp && Math.Abs(previousShot.End - start) < 1e-8;
            var priorExchange = continues ? previousShot!.Exchange : null;
            double duration = Duration(fact) * (continues ? .66 : 1) + (fact.Contest != null ? ApproachHoldSeconds : 0);
            // 独立交手同时起脚，按事实顺序收势。需要等待落点时保留原有的出手节奏。
            double recoveryExtension = isExchange && lastExchange != null
                ? Math.Max(0, lastExchange.End + .001 - start - duration) : 0;
            var cue = new PresentationCue(fact, before, frame.Snapshot, start, duration, recoveryExtension, Generation)
            {
                Exchange = isExchange ? new DuelExchange(fact)
                {
                    StrikePoints = frame.StrikePoints?.TryGetValue(fact.Sequence, out int points) == true ? points : null
                } : null,
                IsCloseUp = closeUp,
                PreviousExchange = priorExchange
            };
            if (isExchange) lastExchange = cue;
            if (continues) previousShot!.ContinuesOnStage = true;
            _timeline.Add(cue);
            if (fact.ContestId is { } injuryContest && fact.Damage is { } hit && (hit.HpDamage > 0 || hit.ShieldAbsorbed > 0))
            {
                var shot = _timeline.LastOrDefault(c => c.Event.ContestId == injuryContest && c.Event.Contest != null);
                // 接触前可以用扣血替换护盾反馈。接触后的数值照常显示，脚步保持连续。
                if (shot?.Exchange is { } exchange && _elapsed <= shot.ContactTime &&
                    (exchange.ContestImpact == null || exchange.ContestImpact.HpDamage == 0 && hit.HpDamage > 0))
                    exchange.ContestImpact = hit;
            }
            Reserve(cue);
        }
        var active = ActiveIds(frame.Snapshot);
        if (!active.SequenceEqual(ActiveIds(previous)))
            // 站位求解按整批落点提交。演员何时离场由各自的败退动作决定。
            rosterChanges.Enqueue((frame.Tick, Math.Max(_elapsed, lastExchange?.End ?? 0), active));

        var generation = Generation;
        ApplyAtTime();
        if (Generation != generation) return;
        if (frame.Events.Count == 0) SnapshotSettled?.Invoke(frame.Snapshot);
    }

    private void InitializeFootwork(BattleSnapshot snapshot)
    {
        var byId = snapshot.Participants.ToDictionary(npc => npc.Id);
        var roster = snapshot.ParticipantOrder?.Where(byId.ContainsKey).Select(id => byId[id]).ToArray();
        Footwork = new BattleStageFootwork(snapshot.CombatSeed, roster ?? snapshot.Participants);
    }

    private static int[] ActiveIds(BattleSnapshot snapshot) =>
        snapshot.Participants.Where(npc => npc.Status == "Active").Select(npc => npc.Id).ToArray();

    private bool AdvanceRoster(double time, int beforeTick)
    {
        bool changed = false;
        while (rosterChanges.TryPeek(out var roster) && roster.Time <= time + 1e-9 && roster.Tick < beforeTick)
        {
            rosterChanges.Dequeue();
            Footwork?.SetActive(roster.Active);
            changed = true;
        }
        return changed;
    }

    private void SettleFootwork(BattlePresentationFrame? frame = null)
    {
        if (Footwork == null) return;
        foreach (var cue in _timeline.Where(c => !c.Completed && c.Exchange != null).OrderBy(c => c.Event.Sequence))
        {
            AdvanceRoster(double.MaxValue, cue.Event.Tick);
            if (Footwork.Plan(cue.Event) is { } move) Footwork.Commit(move);
        }
        AdvanceRoster(double.MaxValue, int.MaxValue);
        if (frame == null) return;
        foreach (var fact in frame.Events)
            if (IsExchange(fact) && Footwork.Plan(fact) is { } move) Footwork.Commit(move);
        Footwork.SetActive(ActiveIds(frame.Snapshot));
    }

    internal static int? Departure(StagePresentationEvent fact) =>
        fact.Changes is [StageStatusChange { After: CombatantStatus.Defeated } status] ? status.NpcId : null;

    internal static bool IsCast(StagePresentationEvent fact) =>
        fact is { ContestId: null, Applied.IsPassive: false, Card: { } card } && card.Keywords.Contains("FaShu");

    private void Recover(BattlePresentationFrame frame, string message, bool replayFrame = false)
    {
        SettleFootwork(replayFrame ? frame : null);
        ClearPlayback(); Diagnostic = message; _lastTick = frame.Tick; _lastSequence = frame.LastSequence;
        _latest = DisplaySnapshot = frame.Snapshot;
        if (Footwork == null) InitializeFootwork(frame.Snapshot);
        else Footwork.SetActive(ActiveIds(frame.Snapshot));
        SnapshotSettled?.Invoke(frame.Snapshot);
    }

    public void Update(double delta)
    {
        if (!double.IsFinite(delta) || delta < 0) throw new ArgumentOutOfRangeException(nameof(delta));
        // 单个镜头及前置资源过渡按原速播放。舞台确有积压时才追赶，文字寿命不参与。
        double blockingEnd = _timeline.Where(c => !c.Completed && IsShortTransition(c.Event))
            .Select(c => c.End).DefaultIfEmpty(_elapsed).Max();
        var firstShot = _timeline.FirstOrDefault(c => !c.Completed && c.Exchange != null);
        double playbackWindow = firstShot == null ? .8 : firstShot.Duration + .45;
        double speed = Math.Clamp((blockingEnd - _elapsed) / playbackWindow, 1, 16);
        _elapsed += delta * speed;
        ApplyAtTime();
    }

    private void ApplyAtTime()
    {
        // 每个时点只过一次。相同时刻先交付前因，再启动依赖它的动作。
        var transitions = new List<(double Time, int Phase, PresentationCue Cue, int Order)>();
        for (int i = 0; i < _timeline.Count; i++)
        {
            var cue = _timeline[i];
            if (!cue.Started && cue.Start <= _elapsed + 1e-9) transitions.Add((cue.Start, 0, cue, i));
            if (!cue.Applied && cue.ApplyTime <= _elapsed + 1e-9) transitions.Add((cue.ApplyTime, 1, cue, i));
            if (!cue.Completed && cue.End <= _elapsed + 1e-9) transitions.Add((cue.End, 2, cue, i));
        }
        foreach (var (time, phase, cue, _) in transitions.OrderBy(t => t.Time).ThenBy(t => t.Order).ThenBy(t => t.Phase))
        {
            if (cue.Generation != Generation) return;
            bool rosterChanged = AdvanceRoster(time, cue.Event.Tick);
            switch (phase)
            {
                case 0:
                    cue.Started = true;
                    StartedCueCount++;
                    if (cue.Exchange != null) cue.SetMotion(Footwork?.Plan(cue.Event));
                    DisplaySnapshot = BattlePresentationState.Begin(DisplaySnapshot, cue.Event);
                    CueStarted?.Invoke(cue);
                    break;
                case 1:
                    cue.Applied = true;
                    DisplaySnapshot = BattlePresentationState.Apply(DisplaySnapshot, cue.Event);
                    CueApplied?.Invoke(cue);
                    break;
                case 2:
                    cue.Completed = true;
                    cue.Progress = 1;
                    CompletedCueCount++;
                    if (Footwork != null && cue.Motion != null && Footwork.Plan(cue.Event) is { } landing)
                    {
                        cue.SetMotion(Footwork.Commit(landing));
                        RevalidateMovingActors(time);
                    }
                    if (cue.DepartureId is int lost) animatedDepartures.Add(lost);
                    CueCompleted?.Invoke(cue);
                    break;
            }
            if (cue.Generation != Generation) return;
            if (rosterChanged) RevalidateMovingActors(time);
        }
        if (AdvanceRoster(_elapsed, int.MaxValue)) RevalidateMovingActors(_elapsed);
        _timeline.RemoveAll(c => c.Completed);
        _active.Clear();
        foreach (var cue in _timeline.Where(c => c.Started))
        {
            cue.Sample(_elapsed);
            _active.Add(cue);
        }
        foreach (var key in _ready.Where(p => p.Value <= _elapsed).Select(p => p.Key).ToArray()) _ready.Remove(key);
        if (_latest.IsFinished && IsIdle)
            DisplaySnapshot = DisplaySnapshot with { IsFinished = true, Result = _latest.Result };
        var generation = Generation;
        foreach (var pair in _frames.Where(p => !_timeline.Any(c => c.Event.Tick == p.Key)).OrderBy(p => p.Key).ToArray())
        {
            _frames.Remove(pair.Key);
            SnapshotSettled?.Invoke(pair.Value.Snapshot);
            if (Generation != generation) return;
        }
    }

    private void RevalidateMovingActors(double time)
    {
        if (Footwork == null) return;
        foreach (var active in _timeline.Where(c => c.Started && !c.Completed && c.Motion != null))
        {
            active.Sample(time);
            active.SetMotion(Footwork.Plan(active.Event));
        }
    }

    private static bool IsExchange(StagePresentationEvent fact) => fact.Contest != null || IsDirectStrike(fact);

    // 常速和慢放保留玩家全部交手特写。快速播放时直击仍在原场景演出。
    internal static bool ShouldCloseUp(StagePresentationEvent fact, int? playerId, double playbackSpeed)
    {
        if (fact.Contest == null && (playbackSpeed > 1 || !IsDirectStrike(fact))) return false;
        var (first, second) = Actors(fact);
        return first == playerId || second == playerId;
    }

    private static (int First, int Second) Actors(StagePresentationEvent fact) => fact.Contest is { } contest
        ? (contest.Left.NpcId, contest.Right.NpcId)
        : (fact.Damage!.SourceNpcId!.Value, fact.Damage.TargetNpcId);

    // 直击由核心的 Straight 处理流程携带 ActionId；被动和环境伤害只显示实际扣血与扣盾。
    internal static bool IsDirectStrike(StagePresentationEvent fact) =>
        fact.ActionId.HasValue && !fact.ContestId.HasValue && !fact.EffectId.HasValue &&
        fact.Damage is { SourceNpcId: int source } damage && source != damage.TargetNpcId &&
        damage.DamageType is "Zhan" or "Da" or "Ci" or "SheJi";

    private static bool IsShortTransition(StagePresentationEvent e) => e.ManaAssigned != null || e.CardUsed != null ||
        e.CardAdded != null || e.LeavesBackpack || e.Pending != null || IsExchange(e);
    private static double Duration(StagePresentationEvent fact) => fact.Kind switch
    {
        StagePresentationKind.ManaAssigned => .18,
        StagePresentationKind.ManaRemoved => .36,
        StagePresentationKind.CardUsed => .10,
        StagePresentationKind.PendingChanged when fact.Pending is { Entered: true } && fact.Card is { Cells.Count: > 0 } => PendingFlightSeconds,
        StagePresentationKind.ContestResolved => DuelExchange.Winner(fact.Contest)?.ContestType switch
        {
            "Dodge" => 1.80,
            "Block" or "Parry" => 1.94,
            "Da" => 2.40,
            _ => 2.24
        },
        StagePresentationKind.CardAddedToBackpack => .40,
        StagePresentationKind.CardRecalledFromBackpack => .25,
        StagePresentationKind.StateChanged when Departure(fact).HasValue => .61,
        StagePresentationKind.CardApplied => .70,
        StagePresentationKind.CultivationGained => .90,
        StagePresentationKind.ManaDrawPaid => .85,
        StagePresentationKind.DamageResolved when IsDirectStrike(fact) => fact.Damage switch
        {
            { HpDamage: 0 } => 1.36,
            { DamageType: "Da" } => 1.82,
            { DamageType: "SheJi" } => 1.48,
            _ => 1.56
        },
        StagePresentationKind.DamageResolved => .80,
        _ => 0
    };

    // CardApplied 在执行完毕才封存。先排它的施法动画，让同次效果在释放点交付。
    private static IEnumerable<StagePresentationEvent> PlaybackOrder(BattlePresentationFrame frame)
    {
        var casts = frame.Events.Where(e => e.EffectId.HasValue && IsCast(e)).ToDictionary(e => e.EffectId!.Value);
        foreach (var fact in frame.Events)
        {
            if (fact.EffectId is long id && casts.Remove(id, out var cast)) yield return cast;
            if (!IsCast(fact) || fact.EffectId == null) yield return fact;
        }
    }

    private void Reserve(PresentationCue cue)
    {
        var fact = cue.Event;
        void Hold(string key, double until) => _ready[key] = Math.Max(_ready.GetValueOrDefault(key), until);

        foreach (string key in HoldKeys(fact)) Hold(key, cue.End);
        foreach (string key in ValueKeys(fact)) Hold(key, cue.ApplyTime);
        if (fact.ManaAssigned is { } transfer)
            Hold(CellKey(fact.NpcId, transfer.SourceCell), cue.Start);
        Hold("cause:" + fact.Sequence, cue.ApplyTime);
        Hold("settled:" + fact.NpcId, cue.ApplyTime);
        if (cue.Exchange is { } exchange)
        {
            Hold("contact:" + exchange.LeftNpcId, cue.ContactTime);
            Hold("contact:" + exchange.RightNpcId, cue.ContactTime);
            if (fact.ContestId is long contestId) Hold("contest-contact:" + contestId, cue.ContactTime);
        }
        if (fact.Applied != null && fact.EffectId.HasValue) Hold("effect:" + fact.EffectId, cue.ApplyTime);
    }

    private static string CellKey(int owner, PresentationCell cell) => $"cell:{owner}:{cell.X}:{cell.Y}";

    private static IEnumerable<string> ValueKeys(StagePresentationEvent fact)
    {
        if (fact.Damage is { } hit) yield return $"value:{hit.TargetNpcId}:Hp";
        if (fact.ManaRemoved != null) yield return CellKey(fact.NpcId, fact.ManaRemoved.Cell);
        foreach (var change in fact.Changes)
        {
            if (change is StageValueChange value) yield return $"value:{value.NpcId}:{value.Field}";
            if (change is StageStatusChange status) yield return "status:" + status.NpcId;
            if (change is StageCardChange card) yield return "card:" + card.CardId;
            if (change is StageEquipmentChange equipment) yield return "equipment:" + equipment.EquipmentId;
            if (change is StageBuffChange buff) yield return "buff:" + (buff.After ?? buff.Before!).ObservationId;
            if (change is StageCellChange cell) yield return CellKey(cell.NpcId, cell.Cell);
        }
    }

    private static IEnumerable<string> WaitKeys(StagePresentationEvent e)
    {
        // 终局清理可能在同一步销毁临时伤口。先播完败退，不能提前把超限的 SP 减回去。
        yield return "status:" + e.NpcId;
        if (e.ManaAssigned != null) yield return CellKey(e.NpcId, e.ManaAssigned.SourceCell);
        if (e.CauseSequence is long cause) yield return "cause:" + cause;
        foreach (string key in ValueKeys(e)) yield return key;
        if (e.Changes.Count > 0 || e.CardAdded != null || e.ManaDrawMp > 0)
            yield return "contact:" + e.NpcId;
        if (e.Changes is [StageValueChange { Field: "Target", Before: int old }])
            yield return "status:" + old;
        if (Departure(e) is int lost)
        {
            yield return "actor:" + lost;
            yield return "settled:" + lost;
            yield return "pending:" + lost;
        }
        // 飞入储物阵需要看见背包，先让与本人有关的交手收镜。
        if (e.CardAdded != null) yield return "actor:" + e.NpcId;
        if (e.Card != null) yield return "card:" + e.Card.Id;
        if (e.CardAdded != null || e.LeavesBackpack)
            yield return "backpack-change:" + e.NpcId;
        if (e.ActionId.HasValue) yield return "action:" + e.ActionId;
        if (e.ParentActionId.HasValue) yield return "action:" + e.ParentActionId;
        if (e.ContestId is { } contestId)
            yield return (e.Contest == null ? "contest-contact:" : "contest:") + contestId;
        if (e.EffectId.HasValue) yield return "effect:" + e.EffectId;
        if (e.Pending != null) yield return "pending:" + e.NpcId;
        if (IsExchange(e))
        {
            var actors = Actors(e);
            yield return "actor:" + actors.First;
            yield return "actor:" + actors.Second;
        }
        if (IsDirectStrike(e) && e.Damage is { DamageType: not "SheJi", SourceNpcId: int striker })
            yield return "pending:" + striker;
        if (e.Contest != null)
        {
            foreach (var side in new[] { e.Contest.Left, e.Contest.Right })
            {
                if (side.ContestType != "SheJi") yield return "pending:" + side.NpcId;
                yield return "card:" + side.Card.Id;
                if (side.ActionId.HasValue) yield return "action:" + side.ActionId;
            }
        }
    }

    private static IEnumerable<string> HoldKeys(StagePresentationEvent e)
    {
        if ((e.ManaAssigned != null || e.CardUsed != null || e.CardAdded != null ||
            e.LeavesBackpack) && e.Card != null)
            yield return "card:" + e.Card.Id;
        if (e.CardAdded != null || e.LeavesBackpack)
            yield return "backpack-change:" + e.NpcId;
        if ((e.ManaAssigned != null || e.CardUsed != null || e.Pending is { Entered: true }) && e.ActionId.HasValue)
            yield return "action:" + e.ActionId;
        if (e.Pending != null) yield return "pending:" + e.NpcId;
        if (IsExchange(e))
        {
            var actors = Actors(e);
            yield return "actor:" + actors.First;
            yield return "actor:" + actors.Second;
        }
        if (e.Contest != null)
        {
            if (e.Contest.Left.ContestType != "SheJi") yield return "pending:" + e.Contest.Left.NpcId;
            if (e.Contest.Right.ContestType != "SheJi") yield return "pending:" + e.Contest.Right.NpcId;
            if (e.ContestId.HasValue) yield return "contest:" + e.ContestId;
        }
    }
}
