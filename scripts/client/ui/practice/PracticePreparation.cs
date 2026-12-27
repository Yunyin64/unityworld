using Godot;
using System;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI.Practice;

/// <summary>修炼准备与回放共用一块盘面。开始后只显示本次记录和已经提交的收功结果。</summary>
public partial class PracticePreparation : Control
{
    private readonly ObserverArtCatalog art = new();
    private BackpackView board = null!;
    private ObserverBackpackView grid = null!;
    private ObserverPresentationLayer effects = null!;
    private ObserverManaDrawText drawCost = null!;
    private ObserverArena arena = null!;
    private Control columns = null!, shade = null!, boardSlot = null!, stageSlot = null!;
    private Control stageHud = null!, stats = null!, controls = null!;
    private TextureRect meditation = null!;
    private Button pause = null!, speed = null!, skip = null!, leave = null!;
    private Label runTitle = null!, report = null!;
    private PlayerLoadoutView? loadout;
    private BackpackCell[] visibleCells = [];
    private Button start = null!;
    private Button prepare = null!;
    private Label message = null!;
    private PracticePlayback? playback;
    private float travel;
    private bool finished;
    private string methodName = "";

    /// <summary>请求以当前保存的构筑开始修炼。</summary>
    public event Action? StartRequested;

    /// <summary>请求为当前修士打开紫府。</summary>
    public event Action? PrepareRequested;

    /// <summary>请求关闭准备页，返回进入前的视角。</summary>
    public event Action? BackRequested;

    internal bool HasStarted => playback != null || finished;

    /// <summary>连接本页的按钮与只读盘面。</summary>
    public override void _Ready()
    {
        SetProcess(false);
        arena = GetNode<ObserverArena>("%Arena");
        arena.PresentationFrozen = true;
        shade = GetNode<Control>("%Shade");
        columns = GetNode<Control>("%Columns");
        boardSlot = GetNode<Control>("%BoardSlot");
        stageSlot = GetNode<Control>("%StageSlot");
        grid = GetNode<ObserverBackpackView>("%Grid");
        meditation = GetNode<TextureRect>("%Meditation");
        meditation.Texture = GameBootstrap.Assets.UiImage("loadout.actor");
        meditation.SelfModulate = UiPalette.Get("practice.actor");
        board = GetNode<BackpackView>("%Board");
        board.Configure(art, FitBoard);
        board.DrawBackground += DrawRings;
        board.DrawOverlay += DrawScan;
        message = GetNode<Label>("%Message");
        start = GetNode<Button>("%StartButton");
        prepare = GetNode<Button>("%PrepareButton");
        start.Pressed += () => StartRequested?.Invoke();
        prepare.Pressed += () => PrepareRequested?.Invoke();
        GetNode<Button>("%BackButton").Pressed += () => { if (playback == null) BackRequested?.Invoke(); };

        effects = GetNode<ObserverPresentationLayer>("%Effects");
        stageHud = GetNode<Control>("%StageHud");
        stats = GetNode<Control>("%Stats");
        drawCost = stats.GetNode<ObserverManaDrawText>("Mp/DrawCost");
        controls = GetNode<Control>("%Playback");
        runTitle = GetNode<Label>("%RunTitle");
        report = GetNode<Label>("%Report");
        pause = GetNode<Button>("%Pause");
        speed = GetNode<Button>("%Speed");
        skip = GetNode<Button>("%Skip");
        leave = GetNode<Button>("%Leave");
        pause.Pressed += TogglePause;
        speed.Pressed += () => { playback?.NextSpeed(); Present(); };
        skip.Pressed += Skip;
        leave.Pressed += () => BackRequested?.Invoke();

        // 盘面不归容器排版。两个参照矩形在 UI 缩放后会自动更新。
        columns.ItemRectChanged += Arrange;
        boardSlot.ItemRectChanged += Arrange;
        stageSlot.ItemRectChanged += Arrange;
        Arrange();
    }

    /// <summary>首次进入或整备返回时重读同一角色。预览不创建局内场景，也不触发任何卡牌。</summary>
    public void Open(Npc actor, int durationWeeks)
    {
        // 直接取已提交的布局和入场选择，紫府中未保存的摆位不参与预览。
        var layout = actor.GetBackpackSnapshot();
        var cards = actor.GetStageCardSnapshot();
        var saved = PlayerLoadoutView.Read(actor, cards, layout, [], null, null);
        loadout = saved;
        var field = saved.BoardField();
        var pieces = saved.BoardPieces(actor.Id,
            card => saved.Describe(card, layout, cards.MainGongFaLevel, art, editable: false));
        // 备战卡可以贴在有效格以外，缩放时也必须完整显示。
        visibleCells = field.Concat(pieces.SelectMany(piece => piece.Cells)).ToArray();
        board.ResetBoard();
        board.Present(field, pieces);

        var book = cards.MainGongFaCardId is int id ? GongFaMgr.Instance.GetById(id) : null;
        var method = book == null ? null : CultivationDefineMgr.Instance.Get(book.DefineId);
        GetNode<Label>("%ActorName").Text = actor.GetName();
        GetNode<Label>("%Realm").Text = PlayerLoadoutAttributes.RealmName(actor);
        GetNode<Label>("%Duration").Text = $"{durationWeeks} 周";
        methodName = method?.DisplayName ?? "未装配主功法";
        GetNode<Label>("%Method").Text = methodName;
        GetNode<Label>("%Scan").Text = method == null ? "—" : BackpackScanPreview.ModeName(method.ScanMode);
        GetNode<Label>("%MethodProgress").Text = method == null ? "—" : $"{book!.CurrentPoint} / {method.MaxPoint}";
        var effect = GetNode<Label>("%PracticeEffect");
        effect.Text = book == null ? "" : CardDefineMgr.Instance.Get(book.DefineId).Desc;
        effect.Visible = !string.IsNullOrWhiteSpace(effect.Text);
        var progress = GetNode<ProgressBar>("%ProgressBar");
        progress.MaxValue = Math.Max(1, method?.MaxPoint ?? 1);
        progress.Value = book?.CurrentPoint ?? 0;
        GetNode<Label>("%Capacity").Text = $"HP  {actor.GetHpMax()}　　 MP  {actor.GetMpMax()}　　 SP  {saved.UsedSp} / {saved.SpMax}";
        meditation.SelfModulate = new Color(Colors.White, method == null ? .84f : .56f);
        start.Text = "开始";
        start.Disabled = method == null;
        ShowMessage(method == null ? "点击「整备」，将功法放入丹田并保存。" : "");
        Show();
        (start.Disabled ? prepare : start).GrabFocus();
    }

    /// <summary>显示本次准备的反馈，长提示可悬停查看全文。</summary>
    public void ShowMessage(string text)
    {
        message.Text = message.TooltipText = text;
    }

    /// <summary>接收完整的闭关记录。背包移动到位后从开场帧开始播放。</summary>
    internal void Begin(PracticePlayback recording, Texture2D? portrait)
    {
        if (HasStarted) return;
        playback = recording;
        stats.GetNode<TextureRect>("Portrait").Texture = portrait;
        start.Disabled = prepare.Disabled = GetNode<Button>("%BackButton").Disabled = true;
        GetViewport().GuiReleaseFocus();
        columns.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Disabled;
        grid.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Disabled;
        board.ClearHover();
        DetailTips.ClearPinnedCards(board);
        arena.Modulate = Colors.Transparent;
        arena.Show();
        arena.PresentationFrozen = false;
        SetProcess(true);
    }

    /// <summary>处于整备窗口下方时，不响应本页的返回操作。</summary>
    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!IsVisibleInTree() || input is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
        GetViewport().SetInputAsHandled();
        if (playback == null || finished) BackRequested?.Invoke();
        else if (travel >= 1) TogglePause();
    }

    private void Arrange()
    {
        var origin = GetGlobalTransform().AffineInverse() * boardSlot.GetGlobalTransform();
        var from = origin * new Rect2(Vector2.Zero, boardSlot.Size);
        var to = stageSlot.GetRect();
        float t = Mathf.SmoothStep(0, 1, travel);
        grid.Position = from.Position.Lerp(to.Position, t);
        grid.Size = from.Size.Lerp(to.Size, t);
        float scale = Math.Min(Size.X * .19f / stats.Size.X, Size.Y * .135f / stats.Size.Y);
        stats.Scale = Vector2.One * scale;
        stats.Position = new Vector2(Size.X * .26f, Size.Y * .714f) - stats.Size * scale / 2;
    }

    private void EnterStage(double delta)
    {
        travel = Math.Min(1, travel + (float)delta / .66f);
        float fade = 1 - Mathf.SmoothStep(0, .56f, travel);
        columns.Modulate = shade.Modulate = meditation.Modulate = new Color(Colors.White, fade);
        arena.Modulate = new Color(Colors.White, Mathf.SmoothStep(.08f, .86f, travel));
        Arrange();
        if (travel < 1) return;

        columns.Hide();
        shade.Hide();
        meditation.Hide();
        board.DrawBackground -= DrawRings;
        board.DrawOverlay -= DrawScan;
        // 只切换这块盘面的布局与表现数据源，卡牌节点不会在交接时闪空。
        grid.Configure(art, board);
        grid.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Inherited;
        effects.ConfigurePractice(grid, art);
        playback!.Start();
        stageHud.Show();
        stageHud.Modulate = Colors.Transparent;
        stageHud.CreateTween().TweenProperty(stageHud, "modulate", Colors.White, .22);
        pause.GrabFocus();
        Present();
    }

    /// <summary>过场、回放和收功展示互斥。暂停时不积累播放时间。</summary>
    public override void _Process(double delta)
    {
        var run = playback;
        if (run == null || finished) return;
        try
        {
            if (travel < 1)
            {
                EnterStage(delta);
                return;
            }
            if (run.Advance(delta)) Present();
            if (run.Complete) Finish(run.Replay);
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            ShowInterruptedResult(run.Replay);
        }
    }

    private void TogglePause()
    {
        if (playback == null || finished) return;
        playback.TogglePause();
        Present();
    }

    private void Skip()
    {
        if (playback == null || finished) return;
        playback.Skip();
        try { Present(); }
        finally { Finish(playback.Replay); }
    }

    private void Present()
    {
        if (playback == null || finished) return;
        var frame = playback.Current;
        var snapshot = playback.Snapshot;
        var npc = playback.Display;
        bool playing = !playback.Paused && !snapshot.IsFinished;
        arena.PresentationFrozen = !playing;
        grid.Submit(npc, snapshot.TicksPerBatch, playing, snapshot.Participants[0].Backpack, snapshot.CombatSeed,
            snapshot.Tick, playing ? playback.Speed : 0);
        effects.Submit(playback.Cues);
        drawCost.Submit(npc.Id, playback.Cues);
        stats.GetNode<Label>("Name").Text = npc.Name;
        stats.GetNode<Label>("Hp/Value").Text = Amount(npc.Hp, npc.HpMax);
        stats.GetNode<Label>("Mp/Value").Text = Amount(npc.Mp, npc.MpMax);
        stats.GetNode<Label>("Sp/Value").Text = Amount(npc.Sp, npc.SpMax);
        stats.GetNode<Label>("Shield/Value").Text = npc.Shield.ToString();
        pause.Text = playback.Paused ? "继续" : "暂停";
        speed.Text = $"×{playback.Speed:g}";
        runTitle.Text = $"{methodName}　闭关 {frame.CompletedWeeks} / {playback.Replay.Result.DurationWeeks} 周";
        report.Text = $"基础修炼 +{frame.BasePoints}　　 背包运转 +{frame.OperationPoints}";
    }

    private static string Amount(int current, int? limit) => limit.HasValue ? $"{current}/{limit.Value}" : current.ToString();

    internal void ShowInterruptedResult(PracticeReplay replay)
    {
        if (finished) return;
        columns.Hide();
        shade.Hide();
        meditation.Hide();
        Finish(replay, "回放中断，已收功");
    }

    private void Finish(PracticeReplay replay, string status = "收功")
    {
        var result = replay.Result;
        string bookLimit = result.MethodGain < result.BasePoints + result.OperationPoints ? "（功法已满）" : "";
        string realmLimit = result.RealmGain < result.MethodGain
            ? replay.HasRealm ? "（修为已满）" : "（未入境）"
            : "";
        finished = true;
        SetProcess(false);
        // 收功页保留盘面末帧和结果文字，释放整段回放。
        playback = null;
        drawCost.Submit(null, []);
        arena.PresentationFrozen = true;
        controls.Hide();
        stageHud.Show();
        stageHud.Modulate = Colors.White;
        var last = replay.Frames[^1];
        runTitle.Text = last.StoppedBySp
            ? $"{methodName}　SP 超限收功 · 耗时 {result.DurationWeeks} 周"
            : $"{methodName}　{status} · {result.DurationWeeks} 周";
        report.Text = report.TooltipText =
            (last.StoppedBySp ? $"按已完成的 {last.CompletedWeeks} 周结算　" : "") +
            $"基础练功 +{result.BasePoints}　背包运转 +{result.OperationPoints}\n" +
            $"功法进度 +{result.MethodGain}{bookLimit}　修为 +{result.RealmGain}{realmLimit}　新增伤势 {result.Stage.GainedWounds.Count}";
        leave.Show();
        leave.GrabFocus();
    }

    private BackpackHexGrid FitBoard()
    {
        float radius = Math.Min(board.Size.X, board.Size.Y) / 2 - 4;
        if (loadout == null || visibleCells.Length == 0 || radius < 10) return new(Vector2.Zero, 1);
        return BackpackHexGrid.FitCells(new Rect2(Vector2.Zero, board.Size).Grow(-radius * .14f * (1 - travel)),
            visibleCells, Math.Min(140, radius * .54f), loadout.MainOrigin.Y);
    }

    private void DrawScan()
    {
        if (loadout?.Scan is { } scan)
            scan.Draw(board, board.Grid, loadout.FieldOffset, board.Hovered?.LastCell);
    }

    // 同心环只是修炼场景的装饰，格子、卡面、详情和输入全部由公共背包负责。
    private void DrawRings()
    {
        var center = board.Size / 2;
        float radius = Math.Min(center.X, center.Y) - 4;
        if (radius < 10) return;
        // 同心环在空丹田和实际格盘下共用，避免暗示空丹田已有可用格。
        float fade = 1 - Mathf.SmoothStep(0, .56f, travel);
        var size = Vector2.One * radius * 2;
        board.DrawTextureRect(GameBootstrap.Assets.UiImage("practice.field"), new Rect2(center - size / 2, size),
            false, new Color(Colors.White, fade));
    }
}
