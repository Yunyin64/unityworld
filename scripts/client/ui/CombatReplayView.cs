using Godot;
using System;
using System.Linq;
using UnityWorld.Game.Data;
using Xianxia.Client.Battle;
using Xianxia.Client.UI.Exploration;

namespace Xianxia.Client.UI;

/// <summary>正式战斗只消费这次已结算的回放。进场、重放和返回均不访问临时对手。</summary>
public partial class CombatReplayView : Control
{
    private const float TravelTime = .68f;
    private const float OpeningTime = 1.08f;
    private ObserverBattleLayout layout = null!;
    private BattleReplay? replay;
    private CombatPreparation? preparation;
    private BackpackView[] boards = [];
    private readonly Rect2[] starts = new Rect2[2];
    private Button pause = null!, speed = null!;
    private Control controls = null!, opening = null!, result = null!;
    private Control announcement = null!;
    private TextureRect glow = null!, ring = null!, sweep = null!;
    private Control[] openingPanels = [];
    private Label title = null!;
    private string dataRoot = "";
    private float elapsed;
    private bool returning;

    internal event Action? Finished;
    internal BattleReplay? Replay => replay;
    internal bool Entering => opening.Visible;
    internal bool ShowingResult => result.Visible;
    internal ObserverBattleLayout Layout => layout;

    internal void Begin(BattleReplay recording, CombatPreparation page)
    {
        replay = recording;
        preparation = page;
        dataRoot = GameBootstrap.ResolveDataRoot();
        layout = new ObserverBattleLayout(this, receivingBoards: true);
        foreach (string part in new[] { "Header", "CaseName", "ObserverTitle", "Playback", "Status" })
            layout.Canvas.GetNode<Control>(part).Hide();
        layout.FieldScroll.OffsetTop = 84;
        MoveChild(GetNode<Control>("History"), -1);
        controls = GetNode<Control>("ReplayControls");
        opening = GetNode<Control>("Opening");
        result = GetNode<Control>("Result");
        announcement = GetNode<Control>("Announcement");
        glow = announcement.GetNode<TextureRect>("Glow");
        ring = announcement.GetNode<TextureRect>("Ring");
        sweep = announcement.GetNode<TextureRect>("Sweep");
        title = announcement.GetNode<Label>("Text");
        ring.Texture = GameBootstrap.Assets.UiImage("practice.field");
        glow.Texture = GameBootstrap.Assets.UiImage("effect.glow");
        sweep.Texture = GameBootstrap.Assets.UiImage("effect.spark");

        announcement.Draw += DrawSparks;
        BindResult();
        pause = controls.GetNode<Button>("Pause");
        speed = controls.GetNode<Button>("Speed");
        pause.Pressed += TogglePause;
        speed.Pressed += ChangeSpeed;
        controls.GetNode<Button>("Skip").Pressed += Skip;
        GetNode<Button>("%Replay").Pressed += ReplayAgain;
        GetNode<Button>("%Return").Pressed += Return;
        GetNode<Button>("%Review").Pressed += () => layout.Log.ExpandButton.EmitSignal(BaseButton.SignalName.Pressed);

        // 保持原格盘的画面和身份，移动期间禁用命中。目标区域随窗口实际布局重新取值。
        boards = page.TakeBoards();
        for (int i = 0; i < boards.Length; i++)
        {
            var board = boards[i];
            starts[i] = Bounds(board);
            board.Reparent(opening, false);
            board.SetAnchorsPreset(LayoutPreset.TopLeft);
            board.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Disabled;
        }
        // 舞台背景和卷轴可以先显现，人物与读数只在首帧绑定后淡入。
        openingPanels = [
            layout.Canvas.GetNode<Control>("LeftStats"), layout.Canvas.GetNode<Control>("RightStats"),
            layout.Canvas.GetNode<Control>("FooterLog"), layout.Canvas.GetNode<Control>("CompactLog"),
            layout.Field.GetNode<Control>("LogSlot"), layout.Field.GetNode<Control>("Duel"), layout.Stage,
            .. layout.Packs.SelectMany(pack => new[] { "Title", "Scan", "ScanState" }
                .Select(path => pack.GetParent<Control>().GetNode<Control>(path)))
        ];
        foreach (var panel in openingPanels) panel.Modulate = Colors.Transparent;
        layout.Canvas.Modulate = Colors.Transparent;
        recording.Player.CueApplied += ShowAction;
        recording.Start();
        controls.Hide();
        opening.Show();
        ArrangeBoards(0);
    }

    private Rect2 Bounds(Control control) =>
        (GetGlobalTransformWithCanvas().AffineInverse() * control.GetGlobalTransformWithCanvas()) *
        new Rect2(Vector2.Zero, control.Size);

    private void ArrangeBoards(float travel)
    {
        float t = Mathf.SmoothStep(0, 1, travel);
        layout.Canvas.Modulate = new Color(Colors.White, Mathf.SmoothStep(.05f, .95f, travel));
        preparation!.GetNode<Control>("Body").Modulate = new Color(Colors.White, 1 - Mathf.SmoothStep(0, .70f, travel));
        for (int i = 0; i < boards.Length; i++)
        {
            var to = Bounds(layout.Packs[i]);
            boards[i].Position = starts[i].Position.Lerp(to.Position, t);
            boards[i].Size = starts[i].Size.Lerp(to.Size, t);
        }
    }

    private void LandBoards()
    {
        for (int i = 0; i < boards.Length; i++)
        {
            var grid = layout.Packs[i];
            var board = boards[i];
            grid.GetNode<Control>("BoardSurface").QueueFree();
            board.Reparent(grid, false);
            grid.MoveChild(board, 0);
            board.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            board.ResetBoard();
            grid.Configure(layout.Art, board);
            board.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Inherited;
        }
        preparation!.QueueFree();
        preparation = null;
        Present();
    }

    private void EnterStage(float delta)
    {
        elapsed += delta;
        if (preparation != null)
        {
            ArrangeBoards(Math.Min(1, elapsed / TravelTime));
            if (elapsed < TravelTime) return;
            LandBoards();
        }
        float time = elapsed - TravelTime;
        foreach (var panel in openingPanels) panel.Modulate = new Color(Colors.White, Mathf.SmoothStep(0, .2f, time));
        Announce("战斗开始！", time, false);
        if (time < OpeningTime) return;
        opening.Hide();
        announcement.Hide();
        controls.Show();
        pause.GrabFocus();
        Present();
    }

    // 开场和战果共用落字、掠光和外圈。只采样界面时间，暂停与倍速都不改战斗记录。
    private void Announce(string text, float time, bool hold)
    {
        announcement.Show();
        announcement.AnchorTop = announcement.AnchorBottom = hold ? .25f : .39f;
        announcement.OffsetTop = -98;
        announcement.OffsetBottom = 98;
        announcement.Scale = Vector2.One * Math.Min(1, Math.Min(Size.X / 1500, Size.Y / 960));
        float enter = Mathf.SmoothStep(0, .22f, time);
        float exit = hold ? 0 : Mathf.SmoothStep(.82f, OpeningTime, time);
        announcement.Modulate = new Color(Colors.White, enter * (1 - exit));
        var tint = UiPalette.Get(hold && replay!.Outcome.Winner == CombatTeam.TeamB ? "status.errorLight" : "text.gold");
        title.Text = text;
        title.AddThemeColorOverride("font_color", tint);
        title.Scale = Vector2.One * (1 + .45f * (1 - enter) + .12f * exit);
        ring.Rotation = Mathf.Lerp(-.42f, .14f, Mathf.SmoothStep(0, .95f, time));
        ring.Scale = Vector2.One * (.58f + .36f * Mathf.SmoothStep(0, .48f, time));
        ring.Modulate = new Color(Colors.White, .5f - .26f * Mathf.SmoothStep(.24f, .82f, time));
        glow.Modulate = new Color(tint, .40f * (1 - Mathf.SmoothStep(.12f, .69f, time)));
        float flash = Mathf.SmoothStep(.12f, .65f, time);
        sweep.Position = new Vector2(113 + 485 * flash, 123 - 20 * flash);
        sweep.Rotation = .52f * flash;
        sweep.Modulate = new Color(tint, .95f * Mathf.Sin(Mathf.Pi * flash));
        announcement.QueueRedraw();
    }

    private void DrawSparks()
    {
        float time = ShowingResult ? elapsed : elapsed - TravelTime;
        var tint = title.GetThemeColor("font_color");
        for (int i = 0; i < 30; i++)
        {
            float t = Mathf.Clamp((time - .08f - i % 5 * .036f) / .72f, 0, 1);
            if (t is 0 or 1) continue;
            var direction = Vector2.FromAngle(i * 2.4f) * new Vector2(1.8f, .7f);
            var point = announcement.PivotOffset + direction * (70 + (100 + 13 * (i % 6)) * (1 - (1 - t) * (1 - t)));
            float size = 5 + i % 4 * 3;
            announcement.DrawTextureRect(sweep.Texture, new Rect2(point - Vector2.One * size / 2, Vector2.One * size),
                false, new Color(tint, Mathf.Sin(Mathf.Pi * t)));
        }
    }

    private void ShowAction(PresentationCue cue)
    {
        var fact = cue.Event;
        string? action = fact switch
        {
            { Damage: { HpDamage: > 0 } damage } => $"气血减少 {damage.HpDamage}" +
                (damage.ShieldAbsorbed > 0 ? $"，灵盾抵消 {damage.ShieldAbsorbed}" : ""),
            { Damage.ShieldAbsorbed: > 0 } => $"灵盾抵消 {fact.Damage.ShieldAbsorbed} 点伤害",
            { CardAdded: not null, Card: { } card } => $"「{card.Name}」入阵",
            { CardUsed: not null, Card: { } card } => $"使出「{card.Name}」",
            { ManaDrawMp: > 0 } => $"补灵，消耗 {fact.ManaDrawMp} 灵力",
            _ when cue.DepartureId.HasValue => "败退",
            _ => null
        };
        if (action == null) return;
        int id = fact.Damage?.TargetNpcId ?? fact.NpcId;
        var actor = replay!.Player.DisplaySnapshot.Participants.Single(n => n.Id == id);
        layout.Log.ShowAction($"{actor.Name}　{action}");
    }

    private void ChangeSpeed()
    {
        int index = (layout.PlaybackSpeedIndex + 1) % BattleObserverSession.PlaybackSpeeds.Count;
        layout.SetPlaybackSpeed(index);
        speed.Text = layout.PlaybackSpeed == .5 ? "×1/2" : $"×{layout.PlaybackSpeed:0}";
    }

    private void TogglePause()
    {
        if (replay == null || Entering || ShowingResult) return;
        replay.Paused = !replay.Paused;
        pause.Text = replay.Paused ? "继续" : "暂停";
        Present();
    }

    private void Skip()
    {
        if (replay == null || Entering || ShowingResult) return;
        replay.Skip();
        Present();
        ShowResult();
    }

    private void BindResult()
    {
        var content = result.GetNode<VBoxContainer>("Paper/Inset/Content");
        var outcome = replay!.Outcome;
        content.GetNode<Label>("Duel").Text = $"{outcome.PlayerName}　对阵　{outcome.OpponentName}";
        var wounds = content.GetNode<HFlowContainer>("Wounds");
        var drops = content.GetNode<HFlowContainer>("Drops");
        CombatNotice.ShowCards(wounds, outcome.Wounds.Count == 0 ? "未添新伤" : "新增伤势",
            outcome.Wounds.Select(w => w.DefineId), layout.Art);
        drops.Visible = outcome.Drops.Count > 0;
        if (drops.Visible) CombatNotice.ShowCards(drops, "获得物品", outcome.Drops, layout.Art);
    }

    private void ShowResult()
    {
        controls.Hide();
        result.Show();
        elapsed = 0;
        ShowVerdict();
        GetNode<Button>("%Return").GrabFocus();
    }

    private void ShowVerdict()
    {
        var text = replay!.Outcome.Winner switch
        {
            CombatTeam.TeamA => "玩家胜利！",
            CombatTeam.TeamB => "玩家败退！",
            _ => "未分胜负"
        };
        Announce(text, elapsed, true);
        result.Modulate = new Color(Colors.White, Mathf.SmoothStep(0, .38f, elapsed));
    }

    private void ReplayAgain()
    {
        if (replay == null || returning || !ShowingResult) return;
        result.Hide();
        layout.Log.Reset();
        foreach (var pack in layout.Packs) pack.Clear();
        replay.Restart(layout.PlaybackSpeed);
        pause.Text = "暂停";
        elapsed = TravelTime;
        opening.Show();
        EnterStage(0);
        Present();
    }

    /// <summary>过场和战果不推进逻辑步。战报与正式暂停冻结同一份显示状态。</summary>
    public override void _Process(double delta)
    {
        if (replay == null || returning) return;
        try
        {
            if (Entering) EnterStage((float)delta);
            else if (ShowingResult)
            {
                if (elapsed >= 1) return;
                elapsed += (float)delta;
                ShowVerdict();
            }
            else
            {
                if (!layout.Log.IsExpanded && !replay.Paused)
                    replay.Advance(delta, layout.PlaybackSpeed);
                Present();
                if (replay.Complete && !layout.Log.IsExpanded && !replay.Paused) ShowResult();
            }
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            Leave();
        }
    }

    private void Present()
    {
        var run = replay!;
        bool playing = !Entering && !run.Complete && !run.Paused && !layout.Log.IsExpanded;
        layout.SubmitStage(run.Snapshot, run.Player, playing, run.Snapshot.CombatSeed, run.VisibleRecords, dataRoot);
        if (!playing) layout.Canvas.GetNode<ObserverArena>("Arena").PresentationFrozen = true;
    }

    /// <summary>Esc 依次用于关闭战报、返回探索或切换暂停。</summary>
    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (replay == null || input is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
        GetViewport().SetInputAsHandled();
        if (layout.Log.IsExpanded) layout.Log.CloseButton.EmitSignal(Button.SignalName.Pressed);
        else if (ShowingResult) Return();
        else TogglePause();
    }

    private void Return()
    {
        if (returning || !ShowingResult) return;
        returning = true;
        MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Disabled;
        var fade = CreateTween();
        fade.TweenProperty(this, "modulate", Colors.Transparent, .32).SetTrans(Tween.TransitionType.Sine);
        fade.TweenCallback(Callable.From(Leave));
    }

    /// <summary>窗口关闭时取消未完成的演出，不重新提交战斗。</summary>
    public override void _ExitTree()
    {
        if (replay != null)
        {
            replay.Player.CueApplied -= ShowAction;
            replay.Player.Cancel();
        }
        if (GodotObject.IsInstanceValid(preparation)) preparation!.QueueFree();
    }

    private void Leave()
    {
        if (replay == null) return;
        replay.Player.CueApplied -= ShowAction;
        replay = null;
        SetProcess(false);
        Finished?.Invoke();
    }
}
