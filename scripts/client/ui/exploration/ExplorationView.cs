using System;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Battle;
using Xianxia.Client.Exploration;
using Xianxia.Client.UI.Practice;
using Xianxia.Client.UI.Templates;

namespace Xianxia.Client.UI.Exploration;

/// <summary>在地图上确认目的地，自动或手动逐周结算这段行程。</summary>
public partial class ExplorationView : Control
{
    private ExplorationSession? _session;
    private ExplorationArt _art = null!;
    private ExplorationMap _map = null!;
    private CharacterCell? characterCell;
    private Control? characterWindow;
    private PracticePreparation? practicePage;
    private BehaviorCard? practiceCard;
    private ExplorationSnapshot? pausedJourney;
    private ExplorationHud _hud = null!;
    private Timer _weekTimer = null!;
    private ExplorationSnapshot? _scheduledWeek;
    private TileId _selected;
    private bool _submitting, _automatic = true, _autoPaused;
    private Recruitment? recruitment;
    private Button? recruitmentButton;
    private TemplateSpinePreview? recruitPortrait;

    /// <summary>在新局、地图测试和收徒测试之间复用场景，每次只打开一个会话。</summary>
    public override void _Ready()
    {
        if (GameBootstrap.CurrentMode is not (ClientHostMode.NewGame or ClientHostMode.Exploration or ClientHostMode.Recruitment)) return;
        bool newGame = GameBootstrap.CurrentMode == ClientHostMode.NewGame;
        GetNode<TextureRect>("Mist").SelfModulate = UiPalette.Get("world.mist");
        GetNode<Button>("%ReturnHome").Pressed += GameBootstrap.OpenHome;
        GetNode<Button>("%OpenRecruitment").Visible = !newGame;
        try
        {
            _art = new ExplorationArt();
            _map = GetNode<ExplorationMap>("%LocalMap");
            _map.Configure(_art);
            _weekTimer = GetNode<Timer>("%WeekTimer");
            _weekTimer.Timeout += AdvanceScheduledWeek;
            _hud = new ExplorationHud(this, _art, _map, SetAutomatic, ContinueManually);
            _map.TileSelected += SelectTile;
            _map.ZoomChanged += _hud.ShowZoom;

            _session = newGame ? ExplorationSession.OpenNewGame() : ExplorationSession.Open();
            var state = _session.Snapshot;
            _selected = state.Position;
            if (newGame)
            {
                characterCell = GetNode<CharacterCell>("%CharacterCell");
                characterCell.ZoomRequested += _map.ChangeZoom;
                characterCell.CharacterRequested += OpenCharacterWindow;
                _map.CellBlendChanged += ShowCellBlend;
                _hud.Cards!.CardSelected += SelectBehaviorCard;
                ListenForStories();
            }
            Present(state);
            if (newGame)
            {
                _map.StartInCell();
                ShowPendingStory();
            }
            if (!newGame)
            {
                recruitmentButton = GetNode<Button>("%OpenRecruitment");
                recruitmentButton.Pressed += OpenRecruitment;
            }
            if (GameBootstrap.CurrentMode == ClientHostMode.Recruitment) OpenRecruitment();
            GD.Print($"[Exploration] ready npc={state.NpcId} tile={state.Position} radius={state.Radius} visible={state.Tiles.Count} speed={state.Speed} candidates={state.Candidates.Count}");
        }
        catch (Exception ex)
        {
            ReleaseSession();
            GD.PushError($"[Exploration] {ex}");
            GetNode<Control>("Hud/Place").Hide();
            GetNode<Control>("Hud/IdentityPlate").Hide();
            GetNode<Control>("Hud/PortraitFrame").Hide();
            GetNode<Control>("Hud/Calendar").Hide();
            GetNode<Control>("Hud/Controls").Hide();
            GetNode<Control>("%OpenRecruitment").Hide();
            var diagnostic = GetNode<Label>("%Diagnostic");
            diagnostic.Text = "探索启动失败：" + ex.Message;
            diagnostic.Show();
        }
    }

    private void OpenCharacterWindow(string key) => OpenWindow(key, null);

    // 人物菜单只在近景使用，修炼、探索和事件答复共用两种视角。
    private void OpenWindow(string key, BehaviorCard? action, StoryPrompt? prompt = null)
    {
        if (_session == null || characterCell == null || (action == null && prompt == null && !_map.InCharacterCell) ||
            _submitting || characterWindow != null) return;
        string path = key switch
        {
            "info" => "res://scenes/exploration/CharacterInfo.tscn",
            "zifu" => LoadoutPath,
            "practice" when action != null => "res://scenes/practice/practice_preparation.tscn",
            "story" when prompt != null => "res://scenes/exploration/StoryDialog.tscn",
            _ => ""
        };
        if (path.Length == 0) return;
        var diagnostic = GetNode<Label>("%Diagnostic");
        var actor = _session.CurrentPlayer();
        if (actor == null)
        {
            _weekTimer.Stop();
            _scheduledWeek = null;
            diagnostic.Text = "当前修士已不在这里，无法打开人物窗口。";
            diagnostic.Show();
            return;
        }

        // 保留原场景和行程，只暂停已经预约的续行。窗口独占鼠标和键盘焦点。
        diagnostic.Hide();
        pausedJourney = _scheduledWeek;
        _scheduledWeek = null;
        _weekTimer.Stop();
        GetNode<Control>("Hud").Hide();
        characterCell.SetInteractive(false);
        characterCell.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Disabled;
        try
        {
            MountWindow(path);
            switch (characterWindow)
            {
                case CharacterInfo info:
                    info.Closed += CloseCharacterWindow;
                    info.Open(actor, _art);
                    break;
                case PlayerCardLoadout loadout:
                    loadout.Closed += CloseCharacterWindow;
                    loadout.Open(actor);
                    break;
                case PracticePreparation page when action != null:
                    practicePage = page;
                    practiceCard = action;
                    page.PrepareRequested += OpenPreparationLoadout;
                    page.StartRequested += StartPractice;
                    page.BackRequested += CloseCharacterWindow;
                    RefreshPractice();
                    break;
                case StoryDialog dialog when prompt != null:
                    storyDialog = dialog;
                    dialog.Chosen += ChooseStory;
                    dialog.PrepareRequested += OpenPreparationLoadout;
                    dialog.TreeExiting += StoryDialogExiting;
                    dialog.Open(prompt, _session.Snapshot.Date);
                    break;
                default:
                    throw new InvalidOperationException($"人物窗口缺少对应脚本 {path}");
            }
        }
        catch (Exception error)
        {
            CloseCharacterWindow(restoreStory: false);
            diagnostic.Text = "人物窗口打开失败：" + error.Message;
            diagnostic.Show();
            GD.PushError(error.ToString());
        }
    }

    private const string LoadoutPath = "res://scenes/loadout/player_card_loadout.tscn";

    private void MountWindow(string path)
    {
        var scene = GD.Load<PackedScene>(path) ?? throw new InvalidOperationException($"找不到场景 {path}");
        characterWindow = scene.Instantiate<Control>();
        characterWindow.MouseForcePassScrollEvents = false;
        AddChild(characterWindow);
        characterWindow.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    // 整备只覆盖准备页，不关闭探索会话或恢复行程。紫府保存仍走原来的 SaveDraft。
    private void OpenPreparationLoadout()
    {
        Control? source = (Control?)practicePage ?? (Control?)combatPage ?? storyDialog;
        if (source == null || characterWindow != source || practicePage?.HasStarted == true ||
            _submitting || _session?.CurrentPlayer() is not { } actor) return;
        source.Hide();
        try
        {
            MountWindow(LoadoutPath);
            var loadout = (PlayerCardLoadout)characterWindow!;
            loadout.Closed += CloseCharacterWindow;
            loadout.Open(actor);
        }
        catch (Exception error)
        {
            if (characterWindow != source) ReleaseCharacterWindow();
            characterWindow = source;
            source.Show();
            string issue = "无法打开紫府：" + error.Message;
            practicePage?.ShowMessage(issue);
            combatPage?.ShowMessage(issue);
            storyDialog?.ShowIssue(issue);
            GD.PushError(error.ToString());
        }
    }

    private void RefreshPractice()
    {
        if (practicePage == null || practiceCard == null) return;
        var actor = _session?.CurrentPlayer();
        if (actor == null || !ReferenceEquals(BehaviorMgr.Instance.GetCard(actor.Id, practiceCard.Id), practiceCard))
        {
            CloseCharacterWindow();
            return;
        }
        var definition = BehaviorCardDataMgr.Instance.Get(practiceCard.DefineId);
        practicePage.Open(actor, definition.DurationWeeks);
    }

    private void StartPractice()
    {
        if (_submitting || practicePage == null || characterWindow != practicePage || practiceCard == null ||
            practicePage.HasStarted || _session?.CurrentPlayer() is not { } actor) return;
        _submitting = true;
        PracticeReplay? replay = null;
        try
        {
            (replay, string issue) = PracticeReplay.Run(actor, practiceCard.Id);
            if (replay == null)
            {
                practicePage.ShowMessage(issue);
                return;
            }

            // 闭关已正式提交。探索页立即同步日期，回放结束、跳过和关闭都无需再次收功。
            _session.PracticeSettled(replay.Result);
            practicePage.Begin(new PracticePlayback(replay), _art.Portrait);
            Present(_session.Snapshot);
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            // 只有提交前的失败能回到准备页。提交后即使演出没能打开，也只能查看本次所得。
            if (replay == null) practicePage.ShowMessage(error.Message);
            else practicePage.ShowInterruptedResult(replay);
        }
        finally { _submitting = false; }
    }

    private void CloseCharacterWindow() => CloseCharacterWindow(restoreStory: true);

    private void CloseCharacterWindow(bool restoreStory)
    {
        ReleaseCharacterWindow();
        if (storyDialog != null)
        {
            characterWindow = storyDialog;
            if (CurrentStory() is { } current)
            {
                storyDialog.Open(current, _session!.Snapshot.Date);
                return;
            }
            ReleaseCharacterWindow();
        }
        if (practicePage != null)
        {
            // 从紫府回来只读正式配装。未保存退出时，原构筑自然保留。
            characterWindow = practicePage;
            RefreshPractice();
            return;
        }
        if (combatPage != null)
        {
            // 从紫府回到同一场遭遇。只重读己方正式摆位，敌方模板不再装配。
            characterWindow = combatPage;
            if (_session?.CurrentPlayer() is { } actor && combatOpponent != null &&
                ReferenceEquals(_session.Training?.Opponent, combatOpponent))
            {
                combatPage.RefreshPlayer(actor);
                return;
            }
            ReleaseCharacterWindow();
        }
        if (characterCell == null || _session == null) return;
        characterCell.MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Inherited;
        characterCell.SetInteractive(_map.InCharacterCell);
        GetNode<Control>("Hud").Show();
        _hud.RefreshCards(_session.Snapshot);
        if (_session.CurrentPlayer() == null)
        {
            var diagnostic = GetNode<Label>("%Diagnostic");
            diagnostic.Text = "当前修士已离开，人物窗口已关闭。";
            diagnostic.Show();
        }
        else if (ReferenceEquals(pausedJourney, _session.Snapshot))
            ScheduleNextWeek(_session.Snapshot);
        pausedJourney = null;
        if (restoreStory) ShowPendingStory();
    }

    private void ReleaseCharacterWindow()
    {
        if (characterWindow == null) return;
        if (characterWindow is CharacterInfo info) info.Closed -= CloseCharacterWindow;
        if (characterWindow is PlayerCardLoadout loadout) loadout.Closed -= CloseCharacterWindow;
        if (characterWindow is PracticePreparation page)
        {
            page.PrepareRequested -= OpenPreparationLoadout;
            page.StartRequested -= StartPractice;
            page.BackRequested -= CloseCharacterWindow;
            practicePage = null;
            practiceCard = null;
        }
        if (characterWindow is CombatPreparation battle) ReleaseCombatPreparation(battle);
        if (characterWindow is StoryDialog dialog) DetachStoryDialog(dialog);
        if (characterWindow is CombatReplayView replay) replay.Finished -= FinishCombat;
        characterWindow.Hide();
        characterWindow.QueueFree();
        characterWindow = null;
    }

    private void OpenRecruitment()
    {
        if (_session == null || _submitting) return;
        if (recruitment == null)
        {
            recruitment = GD.Load<PackedScene>("res://scenes/recruitment/recruitment.tscn").Instantiate<Recruitment>();
            recruitment.ReturnToMap += ReturnToMap;
            recruitment.ResetRequested += ResetRecruitmentWorld;
            AddChild(recruitment);
        }
        // 读册期间暂停自动行走，避免操作中的名单因跨代失效。
        _weekTimer.Stop();
        _scheduledWeek = null;
        GetNode<Control>("Hud").Hide();
        _map.Hide();
        recruitment.Open();
    }

    private void ReturnToMap(Npc? actor)
    {
        if (_session == null || recruitment == null) return;
        var previous = _session.Snapshot;
        var snapshot = _session.Observe(actor);
        _selected = snapshot.Position;
        // 单纯开合名册不会解除受阻、无进度等情形触发的自动暂停。
        if (previous.NpcId != snapshot.NpcId || previous.Date != snapshot.Date)
            _autoPaused = snapshot.CanContinueJourney && !(snapshot.Speed > 0);
        if (actor != null)
        {
            var look = BattleActorLook.FromData(actor.AppearanceData);
            _map.SetRecruit(look);
            var portrait = GetNode<TextureRect>("%Portrait");
            if (recruitPortrait == null)
            {
                recruitPortrait = new TemplateSpinePreview
                {
                    MouseFilter = MouseFilterEnum.Ignore, Position = new Vector2(-90, -53), Size = new Vector2(252, 240)
                };
                portrait.GetParent().AddChild(recruitPortrait);
            }
            portrait.SelfModulate = recruitPortrait.SetLook(look) ? Colors.Transparent : Colors.White;
        }
        recruitment.Hide();
        GetNode<Control>("Hud").Show();
        _map.Show();
        Present(snapshot);
        ScheduleNextWeek(snapshot);
    }

    private void ResetRecruitmentWorld(int seed)
    {
        _session?.Dispose();
        _session = null;
        try
        {
            _session = ExplorationSession.Open(seed);
            _autoPaused = false;
            _map.SetRecruit(null);
            recruitPortrait?.SetLook(null);
            GetNode<TextureRect>("%Portrait").SelfModulate = Colors.White;
            recruitment!.Open(reset: true);
        }
        catch (Exception error)
        {
            // 老世界已经卸载，防止继续对已经失效的名册执行收徒。
            recruitment!.Hide();
            GetNode<Control>("Hud").Show();
            GetNode<Control>("%OpenRecruitment").Hide();
            GetNode<Control>("Hud/Controls").Hide();
            var diagnostic = GetNode<Label>("%Diagnostic");
            diagnostic.Text = "世界重置失败，请返回首页。 " + error.Message;
            diagnostic.Show();
            GD.PushError(error.ToString());
        }
    }

    private void SelectTile(TileId tile)
    {
        if (_session == null || _submitting || characterWindow != null) return;
        var state = _session.Snapshot;
        if (!state.Tiles.ContainsKey(tile)) return;
        if (tile != _selected)
        {
            _selected = tile;
            Present(state);
            return;
        }

        // 只有空闲时再点合法邻格才启程。途中可以自由查看地点，续周由当前模式决定。
        if (!state.CommandsEnabled || !state.CanDrawActor || _map.IsTravelAnimating) return;
        if (state.Action.State == "idle" && state.Candidates.Contains(tile)) Submit(state, tile);
    }

    private void Present(ExplorationSnapshot state)
    {
        if (!state.Tiles.ContainsKey(_selected)) _selected = state.Position;
        _map.SetState(state, _selected);
        characterCell?.Present(state, _art);
        _hud.Show(state, _selected, _automatic, _autoPaused);
    }

    private void ShowCellBlend(float blend)
    {
        if (characterCell == null) return;
        // 人物格的地形底色始终不透明，整层淡入覆盖地图。原来的灰雾仍在地图下方。
        characterCell.Visible = blend > 0f;
        characterCell.Modulate = new Color(Colors.White, blend);
        characterCell.SetInteractive(_map.InCharacterCell && characterWindow == null);
        _map.Visible = blend < 1f;
        _hud.ShowCellBlend(blend, _map.Zoom);
    }

    private void SelectBehaviorCard(int npcId, int cardId)
    {
        if (_session == null || _submitting || characterWindow != null || _session.Snapshot.NpcId != npcId) return;
        if (_hud.SelectCard(_session.Snapshot, cardId) is not { } selected) return;
        var definition = BehaviorCardDataMgr.Instance.Get(selected.DefineId);
        if (definition is not { IsBasicAction: true }) return;
        if (definition.BehaviorId == PracticeBehavior.BehaviorIdConstant) OpenWindow("practice", selected);
        else if (definition.BehaviorId == ExploreBehavior.BehaviorIdConstant) Explore(selected);
    }

    private void SetAutomatic(bool enabled)
    {
        if (_session == null || _automatic == enabled) return;
        _automatic = enabled;
        var state = _session.Snapshot;
        _autoPaused = state.CanContinueJourney && !(state.Speed > 0);
        ScheduleNextWeek(state);
        Present(state);
    }

    private void ContinueManually()
    {
        if (!_automatic && _session?.Snapshot is { CanContinueJourney: true } state)
            Submit(state, null);
    }

    private void ScheduleNextWeek(ExplorationSnapshot state)
    {
        _weekTimer.Stop();
        _scheduledWeek = null;
        if (!_automatic || _autoPaused || !state.CanContinueJourney) return;

        // 每次只预约当前行程的下一周，给玩家留出查看进度、切到手动的时间。
        _scheduledWeek = state;
        _weekTimer.Start();
    }

    private void AdvanceScheduledWeek()
    {
        var expected = _scheduledWeek;
        _scheduledWeek = null;
        if (_automatic && expected != null && ReferenceEquals(expected, _session?.Snapshot))
            Submit(expected, null);
    }

    private void Submit(ExplorationSnapshot expected, TileId? destination)
    {
        if (_session == null || _submitting || characterWindow != null) return;
        _submitting = true;
        try
        {
            var state = destination is TileId target
                ? _session.StartMove(expected, target)
                : _session.ContinueMove(expected);
            // 预检拒绝、行程被改或本周无进展时停在现场，避免自动把世界刷过多个空周。
            // 核心已抵达或已故障时 CanContinueJourney 为 false，自然结束计时。
            _autoPaused = state.CanContinueJourney &&
                (!state.MadeTravelProgress || state.Action.Target != (destination ?? expected.Action.Target) || !(state.Speed > 0));
            ScheduleNextWeek(state);
            Present(state);
            GD.Print($"[Exploration] week={state.Date.ElapsedWeeks} npc={state.NpcId} tile={state.Position} action={state.Action.State} progress={state.Action.Progress} {state.Message}");
        }
        finally { _submitting = false; }
    }

    /// <summary>切回首页前解除会话和窗口的订阅。子场景由本页的节点树统一释放。</summary>
    public override void _ExitTree()
    {
        GetNode<Button>("%ReturnHome").Pressed -= GameBootstrap.OpenHome;
        ReleaseSession();
    }

    private void ReleaseSession()
    {
        StopListeningForStories();
        ReleaseCharacterWindow();
        if (practicePage != null || combatPage != null || storyDialog != null)
        {
            // 结束整个会话时若仍在整备，连同隐藏的准备页一并释放。
            characterWindow = (Control?)practicePage ?? (Control?)combatPage ?? storyDialog;
            ReleaseCharacterWindow();
        }
        combatOutcome = null;
        pausedJourney = null;
        if (recruitmentButton != null)
        {
            recruitmentButton.Pressed -= OpenRecruitment;
            recruitmentButton = null;
        }
        if (characterCell != null)
        {
            if (_hud.Cards is { } cards)
            {
                cards.CardSelected -= SelectBehaviorCard;
                cards.Hide();
            }
            characterCell.ZoomRequested -= _map.ChangeZoom;
            characterCell.CharacterRequested -= OpenCharacterWindow;
            _map.CellBlendChanged -= ShowCellBlend;
            characterCell.Hide();
            characterCell = null;
        }
        if (IsInstanceValid(recruitment))
        {
            recruitment!.ReturnToMap -= ReturnToMap;
            recruitment.ResetRequested -= ResetRecruitmentWorld;
            recruitment = null;
        }
        if (IsInstanceValid(_map))
        {
            _map.TileSelected -= SelectTile;
            if (_hud != null) _map.ZoomChanged -= _hud.ShowZoom;
        }
        _hud?.Dispose();
        if (IsInstanceValid(_weekTimer))
        {
            _weekTimer.Stop();
            _weekTimer.Timeout -= AdvanceScheduledWeek;
            _weekTimer = null!;
        }
        _scheduledWeek = null;
        _session?.Dispose();
        _session = null;
    }
}
