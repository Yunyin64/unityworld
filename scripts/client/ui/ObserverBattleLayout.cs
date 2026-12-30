using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Client.Battle;
using Xianxia.Client.Templates;

namespace Xianxia.Client.UI;

/// <summary>绑定正式场景的控件，把观察快照与表现状态路由给各面板。</summary>
internal sealed class ObserverBattleLayout
{
    public Control Canvas { get; }
    public Control Field { get; }
    public ScrollContainer FieldScroll { get; }
    public ObserverArtCatalog Art { get; } = new();
    public ObserverBackpackView[] Packs { get; } = new ObserverBackpackView[2];
    public ObserverActorPanel[] Actors { get; } = new ObserverActorPanel[2];
    public ObserverPendingPanel Pending { get; } = new();
    public ObserverLogPanel Log { get; }
    public ObserverPresentationLayer Effects { get; }
    internal ObserverDuelStage Stage { get; }
    public Button Play { get; }
    public Button Pause { get; }
    public Button Step { get; }
    public Button Restart { get; }
    public Button Return { get; }
    internal Button Slower { get; }
    internal Button Faster { get; }
    internal int PlaybackSpeedIndex { get; private set; } = BattleObserverSession.DefaultSpeedIndex;
    internal double PlaybackSpeed => BattleObserverSession.PlaybackSpeeds[PlaybackSpeedIndex];
    public Label Status { get; }
    public string? PresentationCaption { get; set; }
    private readonly Label _info;
    private readonly Label speedLabel;
    private readonly Label[] _scans = new Label[2], _scanStates = new Label[2];
    private readonly Label caseName;
    private readonly Control _packsArea, _duel, _logView, _footerLog, _fieldLog, _header, _historyPaper;
    private readonly Control _history;
    private readonly Vector2 _headerSize, _paperSize;
    private string? appearanceRoot;

    public ObserverBattleLayout(Control host, Action play, Action pause, Action step, Action restart, Action<int> changePlaybackSpeed)
        : this(host)
    {
        Play.Pressed += play;
        Pause.Pressed += pause;
        Step.Pressed += step;
        Restart.Pressed += restart;
        Restart.TooltipText = "保留当前案例完整输入，重启观察器游戏窗口。";
        Slower.Pressed += () => changePlaybackSpeed(SetPlaybackSpeed(PlaybackSpeedIndex - 1));
        Faster.Pressed += () => changePlaybackSpeed(SetPlaybackSpeed(PlaybackSpeedIndex + 1));
    }

    // 正式回放复用舞台和面板，不绑定测试宿主的单步、重开和窗口控制。
    internal ObserverBattleLayout(Control host, bool receivingBoards = false)
    {
        Canvas = host.GetNode<Control>("%Canvas");
        FieldScroll = Canvas.GetNode<ScrollContainer>("FieldScroll");
        Field = FieldScroll.GetNode<Control>("Field");
        _packsArea = Field.GetNode<Control>("Packs");
        _duel = Field.GetNode<Control>("Duel");
        _fieldLog = Field.GetNode<Control>("LogSlot");
        _footerLog = Canvas.GetNode<Control>("FooterLog");
        _logView = _footerLog.GetNode<Control>("Log");
        _header = Canvas.GetNode<Control>("Header");
        _history = host.GetNode<Control>("History");
        _historyPaper = _history.GetNode<Control>("Paper");
        _headerSize = _header.Size;
        _paperSize = _historyPaper.Size;
        _info = Canvas.GetNode<Label>("Header/Info");
        _info.Text = "正在装配案例…";
        caseName = Canvas.GetNode<Label>("CaseName");
        Play = Canvas.GetNode<Button>("Playback/Play");
        Pause = Canvas.GetNode<Button>("Playback/Pause");
        Step = Canvas.GetNode<Button>("Playback/Step");
        Restart = Canvas.GetNode<Button>("Playback/Restart");
        Slower = Canvas.GetNode<Button>("Playback/Slower");
        Faster = Canvas.GetNode<Button>("Playback/Faster");
        speedLabel = Canvas.GetNode<Label>("Playback/Speed");
        speedLabel.MouseFilter = Control.MouseFilterEnum.Pass;
        Return = Canvas.GetNode<Button>("Return");
        Return.Visible = false;
        SetPlaybackSpeed(PlaybackSpeedIndex);
        Status = Canvas.GetNode<Label>("Status");
        Status.Text = "正在初始化";
        var malePortrait = Canvas.GetNode<TextureRect>("LeftStats/Portrait").Texture;
        var femalePortrait = Canvas.GetNode<TextureRect>("RightStats/Portrait").Texture;
        for (int i = 0; i < 2; i++)
        {
            string side = i == 0 ? "Left" : "Right";
            var pack = _packsArea.GetNode<Control>(side + "Pack");
            pack.GetNode<Label>("Title").Text = i == 0 ? "玩家 · 储物阵" : "目标 · 储物阵";
            _scans[i] = pack.GetNode<Label>("Scan");
            _scans[i].Text = "等待快照";
            _scanStates[i] = pack.GetNode<Label>("ScanState/Progress");
            _scanStates[i].Text = "";
            Packs[i] = pack.GetNode<ObserverBackpackView>("Grid");
            Packs[i].GetNode<Control>("GridPreview").Visible = false;
            if (!receivingBoards) Packs[i].Configure(Art);
            Actors[i] = new ObserverActorPanel(_duel.GetNode<ObserverDuelActor>(side + "Actor"),
                Canvas.GetNode<Control>(side + "Stats"), malePortrait, femalePortrait, Art);
        }
        Stage = Field.GetNode<ObserverDuelStage>("Stage");
        Stage.Configure(this);
        Effects = Field.GetNode<ObserverPresentationLayer>("Effects");
        Effects.Configure(this);
        Log = new ObserverLogPanel(Canvas, _logView, _history);
        host.Resized += Arrange;
        Canvas.Resized += Arrange;
        Field.Resized += Arrange;
        Arrange();
    }

    /// <summary>同步倍率读数与档位两端的按钮状态。</summary>
    internal int SetPlaybackSpeed(int index)
    {
        int highest = BattleObserverSession.PlaybackSpeeds.Count - 1;
        PlaybackSpeedIndex = Math.Clamp(index, 0, highest);
        speedLabel.Text = PlaybackSpeed == .5 ? "×1/2" : $"×{PlaybackSpeed:0}";
        speedLabel.TooltipText = PlaybackSpeed <= 1
            ? "慢放、常速时，对拼和直击都暂停战斗，播放特写。"
            : "快速播放时，只有对拼暂停战斗。直击保留原画面，扫描继续。";
        Slower.Disabled = PlaybackSpeedIndex == 0;
        Faster.Disabled = PlaybackSpeedIndex == highest;
        return PlaybackSpeedIndex;
    }

    // 真正的字号和格子大小只由窗口倍率决定。空间不足时换行或滚动，始终使用同一组节点。
    private void Arrange()
    {
        if (Field.Size.X <= 0 || Canvas.Size.X <= 0) return;
        // 角色按实际落脚点布局。旧的图片占位框比实际远景角色大，不能拿它判断两人是否站得下。
        var leftPack = Packs[0].GetParent<Control>();
        var rightPack = Packs[1].GetParent<Control>();
        float center = Field.Size.X / 2;
        float innerLeft = BoundsIn(Field, leftPack).End.X;
        float innerRight = BoundsIn(Field, rightPack).Position.X;
        float gap = innerRight - innerLeft;
        bool stagger = gap < 596;
        // 战报固定居中，左右两侧都要留足空间，避免补灵时挤住飘字。
        float footerGap = 2 * Math.Min(Canvas.Size.X / 2 - BoundsIn(Canvas, Actors[0].DrawCost).End.X,
            BoundsIn(Canvas, Canvas.GetNode<Control>("RightStats")).Position.X - Canvas.Size.X / 2);
        bool logInField = footerGap < _logView.Size.X * _logView.Scale.X + 16;
        float logHeight = logInField ? _logView.Size.Y * _logView.Scale.Y + 19 : 0;
        Field.CustomMinimumSize = new Vector2(0, 584 + logHeight);
        _packsArea.OffsetBottom = _duel.OffsetBottom = -logHeight;

        float distance = Mathf.Clamp(gap * .28f, 115, 342);
        float left = Math.Max(-distance, innerLeft - center + 58) - Actors[0].ActorSize.X / 2;
        float right = Math.Min(distance, innerRight - center - 58) - Actors[1].ActorSize.X / 2;
        Actors[0].Arrange(left, false);
        Actors[1].Arrange(right, stagger);
        var logParent = logInField ? _fieldLog : _footerLog;
        if (_logView.GetParent() != logParent) _logView.Reparent(logParent, false);
        Log.CompactShortcut.Visible = logInField;

        float headerWidth = Mathf.Clamp((Canvas.Size.X - 2 * (BoundsIn(Canvas, caseName).End.X + 12)) / _header.Scale.X, 80, _headerSize.X);
        _header.OffsetLeft = -headerWidth / 2;
        _header.OffsetRight = headerWidth / 2;
        _header.PivotOffset = new Vector2(headerWidth / 2, 0);
        // 展开战报浮在可见窗口上方；外层滚动过后，收起按钮仍在屏内。
        var paperSize = _paperSize.Min(_history.GetParent<Control>().Size - new Vector2(40, 40));
        _historyPaper.OffsetLeft = -paperSize.X / 2;
        _historyPaper.OffsetRight = paperSize.X / 2;
        _historyPaper.OffsetTop = -paperSize.Y / 2;
        _historyPaper.OffsetBottom = paperSize.Y / 2;
        Stage.RefreshGeometry();
    }

    private static Rect2 BoundsIn(Control parent, Control control) =>
        (parent.GetGlobalTransform().AffineInverse() * control.GetGlobalTransform()) * new Rect2(Vector2.Zero, control.Size);

    public void Submit(IBattleObserverState session, BattlePresentationPlayer player, string directory, string dataRoot)
    {
        var snapshot = player.DisplaySnapshot;
        var latest = session.CurrentSnapshot;
        _info.Text = PresentationCaption ?? $"Tick {latest.Tick}/{session.Case.MaxTicks}   ·   种子 {session.Case.WorldSeed} / {session.Case.CombatSeed}";
        _info.TooltipText = session.Case.ToJson();
        caseName.Text = string.IsNullOrWhiteSpace(session.Case.Name) ? session.Case.Id : session.Case.Name;
        caseName.TooltipText = session.Case.Id;
        SubmitStage(latest, player, session.IsPlaying, session.Case.CombatSeed, player.Reveal(session.Records), dataRoot);
        Status.Text = session.Diagnostic != null ? "观察停止：" + session.Diagnostic.Split('\n')[0]
            : snapshot.Result is { } result ? $"战斗结束 · {result.WinnerTeam} · {result.Reason} · {result.TotalTicks} Tick  |  可查看战报或重开"
            : latest.IsFinished && !player.IsIdle ? "终招结算中"
            : session.WaitingForCloseUp ? (session.IsPlaying ? "交手特写 · 回场后继续扫描" : "已暂停 · 交手特写收尾中")
            : $"{(session.IsPlaying ? "播放中" : "已暂停")} · 单步推进完整 Tick" + (!session.IsPlaying && !player.IsIdle ? " · 表现收尾中" : "");
        if (!string.IsNullOrEmpty(player.Diagnostic)) Status.Text += " · " + player.Diagnostic.Split('\n')[0];
        Status.TooltipText = session.Diagnostic ?? $"本会话日志：{directory}\n数据指纹：{session.DataFingerprint}\n{player.Diagnostic}";
        Play.Disabled = !session.CanAdvance || session.IsPlaying;
        Pause.Disabled = !session.CanAdvance || !session.IsPlaying;
        Step.Disabled = !session.CanAdvance || session.IsPlaying || session.WaitingForCloseUp;
    }

    internal void SubmitStage(BattleSnapshot latest, BattlePresentationPlayer player, bool playing,
        int seed, IReadOnlyList<BattleRecord> records, string dataRoot)
    {
        var snapshot = player.DisplaySnapshot;
        // 同名参战者在画面加序号，事件和战报仍保留真实姓名。
        var repeatedNames = snapshot.Participants.GroupBy(npc => (npc.Team, npc.Name))
            .Where(group => group.Count() > 1)
            .SelectMany(group => group.Select((npc, index) => (npc.Id, Name: $"{npc.Name} {index + 1}")))
            .ToDictionary(npc => npc.Id, npc => npc.Name);
        var participants = repeatedNames.Count == 0 ? snapshot.Participants : snapshot.Participants
            .Select(npc => repeatedNames.TryGetValue(npc.Id, out string? name) ? npc with { Name = name } : npc).ToArray();
        if (appearanceRoot != dataRoot)
        {
            appearanceRoot = dataRoot;
            Stage.SetAppearanceCatalog(GameBootstrap.Assets.Appearance(dataRoot));
        }
        // 旧的纯值视觉样例没有会话身份。正式战例始终传入玩家和可空的实际目标。
        var playerNpc = snapshot.MainPlayerId is int playerId
            ? participants.FirstOrDefault(npc => npc.Id == playerId)
            : participants.FirstOrDefault(npc => npc.Team == "TeamA");
        var targetNpc = snapshot.CurrentTargetId is int targetId
            ? participants.FirstOrDefault(npc => npc.Id == targetId)
            : snapshot.MainPlayerId == null ? participants.FirstOrDefault(npc => npc.Team == "TeamB") : null;
        NpcSnapshot?[] panels = [playerNpc, targetNpc];
        for (int i = 0; i < panels.Length; i++)
        {
            var npc = panels[i];
            Actors[i].DrawCost.Submit(npc?.Id, player.ActiveCues);
            if (npc == null)
            {
                Actors[i].Clear();
                Packs[i].Clear();
                _scans[i].Text = i == 1 ? "无当前目标" : "等待快照";
                _scanStates[i].Text = "";
                continue;
            }
            var scan = latest.Participants.FirstOrDefault(p => p.Id == npc.Id)?.Backpack ?? npc.Backpack;
            // 败退演出占用同一舞台区域，常驻状态在终镜结束后恢复显示。
            bool playingDefeat = player.ActiveCues.Any(c => c.DepartureId == npc.Id);
            Actors[i].Submit(npc, playingDefeat);
            var batch = scan.ScanBatches[scan.BatchIndex];
            var (mode, part) = batch.Mode switch
            {
                BackpackScanMode.TopDown => ("逐行", $"第{batch.Number + 1}行"),
                BackpackScanMode.LeftToRight => ("逐列", $"第{batch.Number + 1}列"),
                _ => ("扩圈", batch.Number == 0 ? "功法本体" : $"第{batch.Number}圈")
            };
            _scans[i].Text = $"{mode} · 第{scan.Round}轮 · {scan.BatchIndex + 1}/{scan.BatchCount}批 · {part}";
            string status = "";
            if (scan.HasteTicks > 0) status += $"  加速 {scan.HasteTicks}";
            if (scan.SlowTicks > 0) status += $"  减速 {scan.SlowTicks}";
            if (scan.StunTicks > 0) status += $"  眩晕 {scan.StunTicks}";
            _scanStates[i].Text = $"进度 {scan.ScanProgress:0.##}/{latest.TicksPerBatch} Tick" +
                (status.Length == 0 ? "  常速" : status);
            Packs[i].Submit(npc, latest.TicksPerBatch, playing, scan, seed, latest.Tick, PlaybackSpeed);
        }
        Pending.Submit(panels, player.ActiveCues);
        Stage.Submit(participants, playerNpc?.Id, targetNpc?.Id, player, playing);
        foreach (var actor in Actors) actor.SetStageLabelOpacity(Stage.BackpackOpacity);
        Effects.Submit(player.ActiveCues);
        Log.Submit(records);
    }

}
