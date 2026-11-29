using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.Data;
using Xianxia.Client.Battle;
using GroundPoint = System.Numerics.Vector2;

namespace Xianxia.Client.UI;

/// <summary>将战斗回放的落点、人物和特效投影到同一个舞台。</summary>
public partial class ObserverDuelStage : Control
{
    internal const float CastRelease = .42f;
    internal enum Pose { Ready, Strike, Guard, Recoil, Cast, Advance, Withdraw, Slash, Smash, Shot, Evade, Kneel, Departed, Windup, FollowThrough, Brace, Land }

    private readonly record struct ActorFrame(Vector2 Foot, float Height, Pose Pose, float Alpha, float Tilt, Color Tint,
        float Time, PresentationCue? Action, float Skid);
    private readonly record struct ActorPosition(GroundPoint Ground, PresentationCue? Action, bool Moves, float SideShift);
    private readonly record struct PoseClock(PresentationCue? Cue, Pose Pose, float Start);
    private static readonly Color[] Ink = [new("8ce3cc"), new("f6ab79")];
    private readonly Dictionary<int, ClientAssetPool.Lease<DuelSpineActor>> spineActors = new();
    private readonly Dictionary<int, double> defeatTimes = new();
    private Dictionary<int, int> actorIndices = new();
    private ActorFrame[] actors = Array.Empty<ActorFrame>();
    private ActorPosition[] positions = Array.Empty<ActorPosition>();
    private PoseClock[] poseClocks = Array.Empty<PoseClock>();
    private (PresentationCue? Cue, string? Element)[] casts = Array.Empty<(PresentationCue?, string?)>();
    private IReadOnlyList<NpcSnapshot> participants = Array.Empty<NpcSnapshot>();
    private IReadOnlyList<PresentationCue> exchanges = Array.Empty<PresentationCue>();
    private BattlePresentationPlayer? playback;
    private NpcAppearanceCatalog? wardrobe;
    private ObserverBattleLayout? _layout;
    private ObserverArena? arena;
    private ColorRect? shade;
    private ObserverContestCard[] _contestCards = Array.Empty<ObserverContestCard>();
    private Color baseShade;
    private PresentationCue? _shot;
    private int? playerId, targetId;
    private string leftTeam = "TeamA";
    private int generation = -1;
    private double frameSeconds;
    private float cameraZoom = 1;
    private float stageFocus;
    private float idleTime;
    private Vector2 cameraOffset;
    private float _unit;
    internal Vector2 ContestReadoutAt { get; private set; }
    internal Vector2 TextLimits { get; private set; }
    internal float BackpackOpacity { get; private set; } = 1;
    internal float ContestCardsOpacity { get; private set; }
    internal bool IsFighting => _shot != null;
    internal bool HoldsDamage(CombatPresentationEvent fact) => exchanges.Any(cue => cue.IsHoldingImpact &&
        (fact == cue.Event || fact.ContestId is { } id && id == cue.Event.ContestId));

    internal void Configure(ObserverBattleLayout layout)
    {
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        _layout = layout;
        arena = layout.Canvas.GetNode<ObserverArena>("Arena");
        shade = layout.Canvas.GetNode<ColorRect>("Shade");
        baseShade = shade.Color;
        _contestCards = [GetNode<ObserverContestCard>("LeftContestCard"), GetNode<ObserverContestCard>("RightContestCard")];
        foreach (var actor in layout.Actors) actor.Image.Hide();
        ConfigureAudio();
    }

    internal void SetAppearanceCatalog(NpcAppearanceCatalog catalog) => wardrobe = catalog;

    /// <summary>退出时归还本场租用的全部演员。</summary>
    public override void _ExitTree() => ReleaseActors();

    private void ReleaseActors()
    {
        foreach (var lease in spineActors.Values) lease.Dispose();
        spineActors.Clear();
    }

    internal void Submit(IReadOnlyList<NpcSnapshot> roster, int? mainPlayer, int? currentTarget,
        BattlePresentationPlayer player, bool isPlaying)
    {
        if (generation != player.Generation)
        {
            generation = player.Generation;
            frameSeconds = player.PresentationSeconds;
            cameraZoom = 1;
            cameraOffset = Vector2.Zero;
            idleTime = 0;
            Array.Clear(poseClocks);
            defeatTimes.Clear();
            ReleaseActors();
        }

        playback = player;
        playerId = mainPlayer;
        targetId = currentTarget;
        participants = roster;
        if (roster.Any(npc => npc.Team == "TeamA")) leftTeam = "TeamA";
        else
        {
            int? first = player.DisplaySnapshot.ParticipantOrder?.FirstOrDefault();
            leftTeam = (roster.FirstOrDefault(npc => npc.Id == first) ?? roster.FirstOrDefault())?.Team ?? "TeamA";
        }
        var allIds = roster.Select(npc => npc.Id).ToHashSet();
        foreach (int id in spineActors.Keys.Where(id => !allIds.Contains(id)).ToArray())
        {
            spineActors[id].Dispose();
            spineActors.Remove(id);
        }
        foreach (var npc in roster)
        {
            if (npc.Status == "Defeated" && !player.IsDeparturePending(npc.Id))
            {
                defeatTimes.TryAdd(npc.Id, player.PresentationSeconds - (player.HasDeparted(npc.Id) ? .61 : 0));
                if (player.PresentationSeconds - defeatTimes[npc.Id] > .60 && spineActors.Remove(npc.Id, out var departed))
                    departed.Dispose();
                continue;
            }
            if (wardrobe != null && !spineActors.ContainsKey(npc.Id) && npc.Appearance is { } look &&
                DuelSpineActor.Rent(look.Rig) is { } lease)
            {
                lease.Instance.Equip(look, wardrobe);
                spineActors.Add(npc.Id, lease);
            }
        }

        exchanges = player.ActiveCues.Where(cue => cue.Exchange != null).ToArray();
        _shot = exchanges.FirstOrDefault(cue => cue.IsCloseUp);
        if (isPlaying && player.AnimationsEnabled) idleTime = (float)(player.PresentationSeconds % 2.4);
        arena!.PresentationFrozen = player.IsHoldingApproach || player.IsHoldingImpact;
        RefreshGeometry();
        SyncAudio(player.Generation);
    }

    internal int IndexOf(int npcId) => actorIndices.TryGetValue(npcId, out int index) ? index : -1;
    internal int Facing(int index) => participants[index].Team == leftTeam ? 1 : -1;
    internal bool IsFocused(int index) => _shot?.Exchange?.Involves(participants[index].Id) == true;
    internal int GroupFocusCount => _shot?.Exchange == null ? 0 : 2;
    internal int? FocusOpponentId => _shot?.Exchange is { } exchange
        ? exchange.LeftNpcId == playerId ? exchange.RightNpcId : exchange.LeftNpcId : null;
    internal Vector2 HeadAt(int index) => actors[index].Foot - new Vector2(0, actors[index].Height * .89f);
    internal Vector2 FootAt(int index) => actors[index].Foot;
    internal GroundPoint AnimatedFootAt(int index) =>
        positions[index].Ground + new GroundPoint(positions[index].SideShift, 0);
    internal string PoseAt(int index) => actors[index].Pose.ToString();
    internal float AlphaAt(int index) => actors[index].Alpha;
    internal float HeightAt(int index) => actors[index].Height;
    internal bool UsesSpineAt(int index) => index < participants.Count && spineActors.ContainsKey(participants[index].Id);
    internal float? CenterLine => playback?.Footwork?.CenterLine;
    internal IReadOnlyDictionary<int, GroundPoint>? GroundFeet => playback?.Footwork?.Feet;
    internal bool BackgroundCoversView
    {
        get
        {
            var bounds = InStage(arena!, new Vector2(0, 0));
            var end = InStage(arena!, arena!.Size);
            var view = _layout!.FieldScroll;
            return new Rect2(bounds - Vector2.One, end - bounds + 2 * Vector2.One)
                .Encloses(new Rect2(InStage(view, Vector2.Zero), InStage(view, view.Size) - InStage(view, Vector2.Zero)));
        }
    }

    internal void RefreshGeometry()
    {
        if (_layout == null || playback == null || Size.X < 2 || Size.Y < 2) return;
        var player = playback;
        actorIndices = participants.Select((npc, index) => (npc.Id, index)).ToDictionary(row => row.Id, row => row.index);
        if (actors.Length != participants.Count)
        {
            actors = new ActorFrame[participants.Count];
            positions = new ActorPosition[participants.Count];
            poseClocks = new PoseClock[participants.Count];
            casts = new (PresentationCue?, string?)[participants.Count];
        }

        float innerLeft = InStage(_layout.Packs[0], new Vector2(_layout.Packs[0].Size.X + 10, 0)).X;
        float innerRight = InStage(_layout.Packs[1], new Vector2(-10, 0)).X;
        if (innerRight - innerLeft < 140)
        {
            innerLeft = Size.X * .14f;
            innerRight = Size.X * .86f;
        }
        float room = innerRight - innerLeft;
        TextLimits = new Vector2(innerLeft, innerRight);
        _unit = Mathf.Clamp(room / 640, .50f, 1.2f);
        float baseHeight = Math.Min(Mathf.Clamp(GetViewportRect().Size.Y * .098f, 64, 128), room * .24f);
        float horizontalInset = Math.Min(room * .16f, baseHeight * .62f);
        var depth = arena!.GroundDepthInArena();
        float back = InStage(_layout.Canvas, arena.Position + new Vector2(0, depth.X)).Y;
        float front = InStage(_layout.Canvas, arena.Position + new Vector2(0, depth.Y)).Y;
        var field = _layout.FieldScroll;
        // 宽窗口的背景可能裁掉地面前沿。优先使用画面上实际可见的石台。
        float visibleFront = InStage(field, field.Size).Y - 26;
        front = Math.Min(front, Math.Max(back + 1, visibleFront));
        ground = new Rect2(innerLeft + horizontalInset, back, room - 2 * horizontalInset, front - back);

        SampleGroundPositions();
        var elapsed = player.PresentationSeconds;
        for (int index = 0; index < participants.Count; index++)
        {
            var npc = participants[index];
            var active = positions[index].Action;
            var foot = GroundAt(AnimatedFootAt(index));
            var cast = player.ActiveCues.LastOrDefault(cue => cue.Event.NpcId == npc.Id && _layout.Art.CastElement(cue.Event) != null);
            casts[index] = (cast, cast == null ? null : _layout.Art.CastElement(cast.Event));
            var pose = Pose.Ready;
            var color = Colors.White;
            float opacity = 1, tilt = 0, height = baseHeight, skid = 0;
            float time = idleTime;
            if (active?.Exchange is { } exchange)
            {
                var fact = active.Event;
                var hit = fact.Damage ?? exchange.ContestImpact;
                var contest = fact.Contest;
                var action = contest == null ? null : contest.Left.NpcId == npc.Id ? contest.Left : contest.Right;
                var kind = action?.ContestType ?? (fact.Damage?.SourceNpcId == npc.Id ? fact.Damage.DamageType : null);
                var move = active.Motion;
                bool moves = move != null && (move.First.NpcId == npc.Id ? move.First.Moves : move.Second.Moves);
                float progress = active.Progress;
                float contact = active.ContactProgress;
                float relative = (progress - contact) * (float)active.MotionDuration;
                bool takesHit = hit?.TargetNpcId == npc.Id && hit.HpDamage > 0;
                bool shielded = hit?.TargetNpcId == npc.Id && hit.ShieldAbsorbed > 0;
                bool evades = Evades(exchange, action);
                pose = kind switch
                {
                    "SheJi" => Pose.Shot,
                    "Zhan" => Pose.Slash,
                    "Da" => Pose.Smash,
                    "Ci" => Pose.Strike,
                    "Dodge" when evades => Pose.Evade,
                    "Shield" or "Block" or "Dodge" => Pose.Guard,
                    _ => Pose.Ready
                };
                if (pose is Pose.Slash or Pose.Smash or Pose.Strike)
                {
                    if (moves && relative < -.31f) pose = Pose.Advance;
                    else if (relative < -.12f) pose = Pose.Windup;
                    else if (relative > .12f) pose = Pose.FollowThrough;
                    tilt = Facing(index) * .08f * Smooth(relative, -.30f, -.08f) * (1 - Smooth(relative, 0, .18f));
                }
                else if (moves && relative < -.12f) pose = Pose.Advance;
                if (moves && progress >= .72f) pose = progress >= .90f && !active.ContinuesOnStage ? Pose.Land : Pose.Withdraw;

                bool heavy = takesHit && HeavyHit(hit);
                float rebound = (progress - active.ImpactProgress) * (float)active.MotionDuration;
                float braceEnd = heavy ? .37f : .30f;
                float rearFootDown = heavy ? .145f : .107f;
                if (relative >= .008f && rebound < braceEnd && takesHit)
                {
                    pose = rebound < rearFootDown ? Pose.Recoil : Pose.Brace;
                    float impact = 1 - Smooth(relative, .055f, .32f);
                    tilt = -Facing(index) * (heavy ? .14f : .095f) * impact;
                    color = new Color(1 + impact * .34f, 1 - impact * .28f, 1 - impact * .34f);
                    if (moves)
                        skid = Smooth(rebound, rearFootDown - .045f, rearFootDown + .02f)
                            * (1 - Smooth(rebound, rearFootDown + .035f, braceEnd));
                    if (pose == Pose.Brace) height *= 1 - .09f * skid;
                }
                else if (relative >= 0 && relative < .17f && shielded) pose = Pose.Guard;
                if (pose != Pose.Ready) time = PoseTime(index, pose, active, relative);
            }
            else if (cast is { Progress: > .06f and < .84f })
            {
                pose = cast.Progress < CastRelease ? Pose.Cast : cast.Progress < .63f ? Pose.Shot : Pose.Land;
                float relative = (cast.Progress - CastRelease) * (float)cast.MotionDuration;
                float release = Smooth(cast.Progress, CastRelease, CastRelease + .083f) * (1 - Smooth(cast.Progress, .58f, .84f));
                tilt = Facing(index) * .063f * release;
                time = PoseTime(index, pose, cast, relative);
            }

            if (npc.Status == "Defeated" && !player.IsDeparturePending(npc.Id))
            {
                float defeat = player.HasDeparted(npc.Id) ? .61f : (float)(elapsed - defeatTimes.GetValueOrDefault(npc.Id));
                opacity = 1 - Smooth(defeat, .17f, .60f);
                pose = opacity > 0 ? Pose.Kneel : Pose.Departed;
                time = Math.Max(0, defeat);
            }
            if (active?.Exchange?.FinishingNpcId == npc.Id && active.Progress > .72f)
            {
                defeatTimes.TryAdd(npc.Id, elapsed - .60);
                pose = Pose.Kneel;
                time = (active.Progress - .72f) * (float)active.MotionDuration;
                opacity = 1 - Smooth(active.Progress, .81f, .99f);
                height *= 1 - .33f * Smooth(active.Progress, .72f, .86f);
            }
            if (pose == Pose.Evade) height *= .90f;
            if (_shot != null && !IsFocused(index))
                opacity *= 1 - .36f * Smooth(_shot.Progress, .10f, .27f) * (1 - Smooth(_shot.Progress, .76f, .98f));
            actors[index] = new ActorFrame(foot, height, pose, opacity, tilt, color, time, active, skid);
        }

        UpdateCamera(elapsed);
        for (int index = 0; index < actors.Length; index++)
        {
            var frame = actors[index];
            actors[index] = frame with { Foot = Project(frame.Foot), Height = frame.Height * cameraZoom };
        }

        var shotFact = _shot?.Event;
        bool hasCards = shotFact?.Contest != null || shotFact?.Damage?.SourceCard != null || shotFact?.Card != null;
        ContestCardsOpacity = hasCards ? Smooth(_shot!.Progress, .08f, .23f) * (1 - Smooth(_shot.Progress, .82f, .98f)) : 0;
        ContestReadoutAt = _shot == null ? Vector2.Zero : ContactAt(_shot) - new Vector2(0, 48 * _unit);
        RefreshContestCards(shotFact);
        QueueRedraw();
    }

    private Rect2 ground;

    private void SampleGroundPositions()
    {
        float leftFront = float.NegativeInfinity, rightFront = float.PositiveInfinity;
        float fixedLeft = float.NegativeInfinity, fixedRight = float.PositiveInfinity;
        for (int index = 0; index < participants.Count; index++)
        {
            var npc = participants[index];
            var cue = exchanges.FirstOrDefault(action => action.Exchange!.Involves(npc.Id));
            bool left = Facing(index) == 1;
            var settled = GroundFeet?.GetValueOrDefault(npc.Id) ?? new GroundPoint(left ? 30 : 70, 60);
            var foot = cue?.FootAt(npc.Id) ?? settled;
            bool moves = cue?.Motion?.For(npc.Id)?.Moves == true;
            positions[index] = new ActorPosition(foot, cue, moves, 0);
            if (npc.Status != "Active" && playback?.IsDeparturePending(npc.Id) != true) continue;
            if (left)
            {
                leftFront = Math.Max(leftFront, foot.X);
                if (!moves) fixedLeft = Math.Max(fixedLeft, foot.X);
            }
            else
            {
                rightFront = Math.Min(rightFront, foot.X);
                if (!moves) fixedRight = Math.Min(fixedRight, foot.X);
            }
        }

        float distance = BattleStageFootwork.MinimumMeleeGap;
        if (rightFront - leftFront >= distance) return;
        float half = distance / 2;
        // 并发靠近时只约束飞行中的角色，固定脚点同时限制了中间留白能移到哪里。
        float lower = fixedLeft + half, upper = fixedRight - half;
        if (lower > upper) return;
        float divider = Math.Clamp((leftFront + rightFront) / 2, lower, upper);
        for (int index = 0; index < positions.Length; index++)
        {
            var actor = positions[index];
            if (!actor.Moves) continue;
            float x = Facing(index) == 1 ? Math.Min(actor.Ground.X, divider - half) : Math.Max(actor.Ground.X, divider + half);
            positions[index] = actor with { SideShift = x - actor.Ground.X };
        }
    }

    private float PoseTime(int index, Pose pose, PresentationCue cue, float relative)
    {
        if (pose is Pose.Strike or Pose.Slash or Pose.Smash or Pose.Shot)
            return Math.Max(0, (pose == Pose.Shot ? .08f : .10f) + relative);
        float time = cue.Progress * (float)cue.MotionDuration;
        var clock = poseClocks[index];
        if (clock.Cue != cue || clock.Pose != pose)
            poseClocks[index] = clock = new PoseClock(cue, pose, time);
        return Math.Max(0, time - clock.Start);
    }

    private Vector2 GroundAt(GroundPoint foot) => ground.Position + ground.Size * new Vector2(foot.X, foot.Y) / 100;
    private Vector2 InStage(CanvasItem item, Vector2 local) => GetGlobalTransform().AffineInverse() * (item.GetGlobalTransform() * local);

    private Vector2 Project(Vector2 point)
    {
        var root = _layout!.Canvas;
        var stageToRoot = root.GetGlobalTransform().AffineInverse() * GetGlobalTransform();
        var origin = arena!.Position;
        return stageToRoot.AffineInverse() * (origin + (stageToRoot * point - origin) * cameraZoom + cameraOffset);
    }

    private void UpdateCamera(double elapsed)
    {
        var close = _shot?.Exchange;
        var closeIndices = close == null ? Array.Empty<int>() : new[] { IndexOf(close.LeftNpcId), IndexOf(close.RightNpcId) };
        var stageToRoot = _layout!.Canvas.GetGlobalTransform().AffineInverse() * GetGlobalTransform();
        var origin = arena!.Position;
        float zoom = 1;
        var offset = Vector2.Zero;
        float closeUp = 0;
        Rect2? focusBounds = null, visibleBounds = null;
        if (closeIndices.Length == 2 && closeIndices.All(index => index >= 0))
        {
            var actorA = actors[closeIndices[0]];
            var actorB = actors[closeIndices[1]];
            // 留出攻击轮廓、头顶文字及一定的拉镜余量。
            var min = stageToRoot * new Vector2(
                Math.Min(actorA.Foot.X - actorA.Height * .57f, actorB.Foot.X - actorB.Height * .57f),
                Math.Min(actorA.Foot.Y - actorA.Height * 1.22f, actorB.Foot.Y - actorB.Height * 1.22f));
            var max = stageToRoot * new Vector2(
                Math.Max(actorA.Foot.X + actorA.Height * .57f, actorB.Foot.X + actorB.Height * .57f),
                Math.Max(actorA.Foot.Y, actorB.Foot.Y) + 20);
            var view = _layout.FieldScroll;
            var viewToRoot = _layout.Canvas.GetGlobalTransform().AffineInverse() * view.GetGlobalTransform();
            var viewMin = viewToRoot * new Vector2(18, 24);
            var viewMax = viewToRoot * (view.Size - new Vector2(18, 20));
            viewMin.X = Math.Max(viewMin.X, (stageToRoot * new Vector2(TextLimits.X, 0)).X);
            viewMax.X = Math.Min(viewMax.X, (stageToRoot * new Vector2(TextLimits.Y, 0)).X);
            var viewSize = (viewMax - viewMin).Max(Vector2.One);
            var bounds = (max - min).Max(Vector2.One);
            focusBounds = new Rect2(min - origin, bounds);
            visibleBounds = new Rect2(viewMin - origin, viewSize);
            float fit = Mathf.Clamp(Math.Min(viewSize.X / bounds.X, viewSize.Y / bounds.Y), 1, 2.35f);
            float approach = _shot!.StartsOnStage ? 1 : Smooth(_shot.Progress, .04f, .23f);
            float retreat = _shot.ContinuesOnStage ? 1 : 1 - Smooth(_shot.Progress, .76f, 1);
            closeUp = approach * retreat;
            var hit = _shot.Event.Damage ?? close?.ContestImpact;
            float reaction = (_shot.Progress - _shot.ImpactProgress) * (float)_shot.MotionDuration;
            float pullback = hit is { HpDamage: > 0 }
                ? (HeavyHit(hit) ? .18f : .10f) * Smooth(reaction, .018f, .17f) * (1 - Smooth(reaction, .20f, .49f))
                : 0;
            zoom = Mathf.Lerp(1, fit, closeUp * (1 - pullback));
            var center = (min + max) / 2;
            var desired = (viewMin + viewMax) / 2;
            offset = ((desired - origin) - (center - origin) * zoom) * closeUp;
        }
        else if (playerId is int id && targetId is int target)
        {
            // 常态保留全员，焦点略向玩家与目标的中点偏移。
            var active = actors.Where(actor => actor.Alpha > 0).ToArray();
            int left = IndexOf(id), right = IndexOf(target);
            if (left >= 0 && right >= 0 && active.Length != 0)
            {
                float start = active.Min(actor => actor.Foot.X - actor.Height * .57f);
                float end = active.Max(actor => actor.Foot.X + actor.Height * .57f);
                float extent = end - start;
                float center = (actors[left].Foot.X + actors[right].Foot.X) / 2;
                zoom = Mathf.Clamp((TextLimits.Y - TextLimits.X) / Math.Max(1, extent), 1, 1.10f);
                float focusX = (stageToRoot * new Vector2(center, 0)).X - origin.X;
                float screenCenterX = (stageToRoot * new Vector2((TextLimits.X + TextLimits.Y) / 2, 0)).X - origin.X;
                float floorCenterY = (stageToRoot * ground.GetCenter()).Y - origin.Y;
                offset = new Vector2(screenCenterX - focusX * zoom, floorCenterY * (1 - zoom));
                float leftEdge = (stageToRoot * new Vector2(start, 0)).X - origin.X;
                float rightEdge = (stageToRoot * new Vector2(end, 0)).X - origin.X;
                float minX = (stageToRoot * new Vector2(TextLimits.X, 0)).X - origin.X;
                float maxX = (stageToRoot * new Vector2(TextLimits.Y, 0)).X - origin.X;
                focusBounds = new Rect2(leftEdge, 0, Math.Max(1, rightEdge - leftEdge), arena.Size.Y);
                visibleBounds = new Rect2(minX, 0, Math.Max(1, maxX - minX), arena.Size.Y);
            }
        }

        float blend = 1 - MathF.Exp(-12 * Math.Max(0, (float)(elapsed - frameSeconds)));
        frameSeconds = elapsed;
        cameraZoom = zoom < cameraZoom ? zoom : Mathf.Lerp(cameraZoom, zoom, blend);
        cameraOffset = cameraOffset.Lerp(offset, blend);
        var backgroundMin = arena.Size * (1 - cameraZoom);
        if (focusBounds is { } group && visibleBounds is { } visible)
        {
            var min = (visible.Position - cameraZoom * group.Position).Max(backgroundMin);
            var max = (visible.End - cameraZoom * group.End).Min(Vector2.Zero);
            // 只在构图有余量时抖动。锁定对象和背景两条边都要留在视野内。
            float afterContact = _shot == null ? -1 : _shot.Progress - _shot.ContactProgress;
            if (afterContact >= 0)
                cameraOffset.X += MathF.Sin(afterContact * 155) * 10 * _unit * (1 - Smooth(afterContact, 0, .13f));
            cameraOffset = new Vector2(min.X <= max.X ? Mathf.Clamp(cameraOffset.X, min.X, max.X) : cameraOffset.X,
                min.Y <= max.Y ? Mathf.Clamp(cameraOffset.Y, min.Y, max.Y) : cameraOffset.Y);
        }
        cameraOffset = cameraOffset.Clamp(backgroundMin, Vector2.Zero);
        arena.Scale = Vector2.One * cameraZoom;
        arena.PivotOffset = cameraZoom > 1.0001f ? cameraOffset / (1 - cameraZoom) : Vector2.Zero;
        stageFocus = closeUp;
        BackpackOpacity = 1 - Smooth(closeUp, .10f, .94f);
        foreach (var pack in _layout.Packs)
        {
            var panel = pack.GetParent<Control>();
            panel.Modulate = new Color(panel.Modulate, BackpackOpacity);
            panel.Visible = BackpackOpacity > .01f;
        }
        shade!.Color = new Color(baseShade, baseShade.A + .43f * closeUp);
    }

    private Vector2 ContactAt(PresentationCue cue)
    {
        var exchange = cue.Exchange!;
        int left = IndexOf(exchange.LeftNpcId), right = IndexOf(exchange.RightNpcId);
        if (left < 0 || right < 0) return Vector2.Zero;
        if (cue.Motion is { } move)
        {
            float height = (actors[left].Height + actors[right].Height) / 2;
            var contact = move.Contact;
            if (move.IsRanged) contact.X += positions[move.First.Moves ? left : right].SideShift;
            else if (cue.Event.Contest != null) contact.X += (positions[left].SideShift + positions[right].SideShift) / 2;
            return Project(GroundAt(contact)) - new Vector2(0, height * .52f);
        }
        return (HeadAt(left) + HeadAt(right)) / 2;
    }

    private static bool Evades(DuelExchange exchange, ContestSidePresentation? side) =>
        side is { ContestType: "Dodge" } && exchange.ContestInjuryTarget != side.NpcId &&
        (exchange.Fact.Contest?.WinnerNpcId is not int winner || winner == side.NpcId);

    internal static bool HeavyHit(DamagePresentation? hit) =>
        hit is { HpDamage: > 0 } && (hit.DamageType == "Da" || hit.HpAfter <= 0 || hit.HpDamage >= Math.Max(5, hit.HpBefore * .45f));

    private static float Smooth(float progress, float from, float to)
    {
        float amount = Mathf.Clamp((progress - from) / (to - from), 0, 1);
        return amount * amount * (3 - 2 * amount);
    }

    /// <summary>按脚下纵深绘制角色，所有交手的特效共享舞台投影。</summary>
    public override void _Draw()
    {
        if (_layout == null) return;
        if (IsFighting) DrawStageLight();
        foreach (int index in Enumerable.Range(0, actors.Length).OrderBy(index => actors[index].Foot.Y))
        {
            DrawActor(index);
            if (casts[index] is { Cue: { } cast, Element: { } element })
                DrawCast(index, cast.Progress, ObserverArtCatalog.ElementColor(element));
        }
        foreach (var cue in exchanges)
            if (cue.Exchange != null) DrawExchange(cue);
        for (int index = 0; index < actors.Length; index++) DrawActorLabel(index);
        for (int side = 0; side < _layout.Packs.Length; side++)
            if (_layout.Packs[side].NpcId is int id && IndexOf(id) >= 0) DrawReadyCard(side);
    }

    private void DrawActor(int index)
    {
        var actor = actors[index];
        var npc = participants[index];
        var spine = spineActors.GetValueOrDefault(npc.Id)?.Instance;
        int facing = Facing(index);
        bool monster = spine == null && npc.NpcType == "Monster";
        var texture = spine == null && !monster ? _layout!.Actors[facing == 1 ? 0 : 1].TextureFor(actor.Pose) : null;
        if (actor.Alpha <= 0 || !monster && spine == null && (texture == null || texture.GetHeight() == 0)) return;
        var ink = Ink[facing == 1 ? 0 : 1];
        DrawSetTransform(actor.Foot + new Vector2(0, 2), 0, new Vector2(1, .20f));
        for (int step = 0; step < 3; step++)
            DrawCircle(Vector2.Zero, actor.Height * (.28f - step * .055f), new Color("020812", actor.Alpha * .22f), true, -1, true);
        if (npc.Id == playerId || npc.Id == targetId)
            DrawArc(Vector2.Zero, actor.Height * .28f, 0, Mathf.Tau, 24, new Color(ink, actor.Alpha * .72f), 1.5f, true);
        if (actor.Skid > 0) DrawSkid(actor.Foot, -facing, actor.Skid);
        float width = texture == null ? 0 : actor.Height * texture.GetWidth() / texture.GetHeight();
        float origin = actor.Pose == Pose.Strike ? facing == 1 ? .35f : .65f : .5f;
        var rect = new Rect2(-width * origin, -actor.Height, width, actor.Height);
        spine?.Sample(actor.Pose.ToString(), actor.Time);
        if (actor.Action is { } cue && actor.Pose is Pose.Strike or Pose.Slash or Pose.Smash)
        {
            float tail = Smooth(cue.Progress, cue.ContactProgress - .25f, cue.ContactProgress - .12f)
                * (1 - Smooth(cue.Progress, cue.ContactProgress - .04f, cue.ContactProgress + .08f));
            var echo = new Color(ink, tail * actor.Alpha * .23f);
            DrawSetTransform(actor.Foot + new Vector2(-facing * 26, 3) * _unit);
            if (spine != null) spine.Draw(this, actor.Height, facing == -1, echo);
            else if (texture != null) DrawTextureRect(texture, rect, false, echo);
        }
        DrawSetTransform(actor.Foot, actor.Tilt);
        var tint = new Color(actor.Tint, actor.Alpha);
        if (spine != null)
        {
            spine.Draw(this, actor.Height, facing == -1, tint);
        }
        else if (monster) DrawMonster(actor, facing);
        else DrawTextureRect(texture!, rect, false, tint);
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawActorLabel(int index)
    {
        var actor = actors[index];
        if (actor.Alpha <= .02f) return;
        var ink = Ink[Facing(index) == 1 ? 0 : 1];
        var font = GetThemeDefaultFont();
        const int fontSize = 16;
        string label = participants[index].Name;
        var at = actor.Foot + new Vector2(-font.GetStringSize(label, fontSize: fontSize).X / 2, 20);
        DrawStringOutline(font, at, label, HorizontalAlignment.Left, -1, fontSize, 4, new Color("14232a", actor.Alpha));
        DrawString(font, at, label, HorizontalAlignment.Left, -1, fontSize, new Color(ink, actor.Alpha));
    }

    // 尚无骨架的妖兽用兽形占位，避免套上另一名参战者的人形外观。
    private void DrawMonster(ActorFrame actor, int facing)
    {
        float gait = actor.Pose is Pose.Advance or Pose.Withdraw ? MathF.Sin(actor.Time * 28) * 6 : 0;
        float lean = actor.Pose is Pose.Strike or Pose.Smash or Pose.Slash ? 10 : actor.Pose == Pose.Recoil ? -8 : 0;
        float crouch = actor.Pose is Pose.Kneel or Pose.Brace ? 10 : 0;
        float scale = actor.Height / 100;
        DrawSetTransform(actor.Foot, actor.Tilt, new Vector2(facing * scale, scale));
        var body = new Color("354556", actor.Alpha);
        var fur = new Color("627786", actor.Alpha);
        DrawPolyline([new(-19, -38 + crouch), new(-27 + gait, -17), new(-22 + gait, -2)], body, 6, true);
        DrawPolyline([new(15, -37 + crouch), new(14 - gait, -17), new(17 - gait, -2)], body, 6, true);
        DrawColoredPolygon([new(-28, -34 + crouch), new(-44, -35 + crouch), new(-59, -48),
            new(-46, -43), new(-32, -45 + crouch), new(-18, -50 + crouch), new(18, -52 + crouch),
            new(27 + lean, -61 + crouch), new(27 + lean, -76 + crouch), new(35 + lean, -65 + crouch),
            new(44 + lean, -66 + crouch), new(46 + lean, -59 + crouch), new(58 + lean, -55 + crouch),
            new(56 + lean, -48 + crouch), new(37 + lean, -47 + crouch), new(25, -34 + crouch),
            new(13, -27 + crouch), new(-14, -30 + crouch)], fur);
        DrawPolyline([new(-11, -32 + crouch), new(-17 - gait, -13), new(-12 - gait, 0)], fur, 6, true);
        DrawPolyline([new(21, -33 + crouch), new(25 + gait, -13), new(29 + gait, 0)], fur, 6, true);
        DrawCircle(new Vector2(43 + lean, -58 + crouch), 2, new Color("ffc887", actor.Alpha), true, -1, true);
    }
}
