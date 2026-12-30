using System;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Save;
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
    // 天下存档没有个人快照，窗口状态不能再由快照是否为空来推断。
    private bool saveOpen;
    private ExplorationSnapshot? saveSnapshot;
    private ExplorationHud _hud = null!;
    private Timer _weekTimer = null!;
    private ExplorationSnapshot? _scheduledWeek;
    private TileId _selected;
    private bool _submitting, _automatic = true, _autoPaused;
    private bool InputBlocked => _submitting || characterWindow != null || saveOpen || ShowingWorld;
    private Recruitment? recruitment;
    private Button? recruitmentButton;
    private TemplateSpinePreview? recruitPortrait;

    /// <summary>正式游戏、地图测试和收徒测试复用场景，每次只打开一个会话。</summary>
    public override void _Ready()
    {
        if (GameBootstrap.CurrentMode is not (ClientHostMode.NewGame or ClientHostMode.Exploration or ClientHostMode.Recruitment)) return;
        // 从首页开新局和读档都使用正式玩家入口。
        bool playerGame = GameBootstrap.CurrentMode == ClientHostMode.NewGame;
        GetNode<TextureRect>("Mist").SelfModulate = UiPalette.Get("world.mist");
        GetNode<Button>("%ReturnHome").Pressed += GameBootstrap.OpenHome;
        GetNode<Button>("%OpenRecruitment").Visible = !playerGame;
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

            _session = playerGame ? GameBootstrap.EnterGame() : ExplorationSession.Open();
            if (playerGame)
            {
                characterCell = GetNode<CharacterCell>("%CharacterCell");
                characterCell.ZoomRequested += _map.ChangeZoom;
                characterCell.CharacterRequested += OpenCharacterWindow;
                _map.CellBlendChanged += ShowCellBlend;
                _hud.Cards!.CardSelected += SelectBehaviorCard;
                _hud.SaveGame.Pressed += OpenSave;
                _hud.SaveDialog.Confirmed += ConfirmSave;
                _hud.SaveDialog.Canceled += CloseSave;
                ListenForStories();
                ConnectSectWorld();
                if (_session.Training == null)
                {
                    OpenSectWorld();
                    return;
                }
            }
            var state = _session.Snapshot;
            _selected = state.Position;
            // 读档只恢复已提交的行程。玩家点「继续」或重新选「自动」后才走下一周。
            if (playerGame && state.CanContinueJourney) _automatic = false;
            Present(state);
            if (playerGame)
            {
                ShowMemberLook();
                _map.StartInCell();
                ShowPendingStory();
            }
            else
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
            if (playerGame) GameBootstrap.EndGame();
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

    // 保存窗口和人物窗口都暂停同一份预约，期间到达的旧 Timeout 不能提交行程。
    private void PauseJourney()
    {
        pausedJourney = _scheduledWeek;
        _scheduledWeek = null;
        _weekTimer.Stop();
    }

    private bool CanLeavePersonalView => !_submitting && characterWindow == null && combatOpponent == null &&
        combatOutcome == null && _hud.SaveGame.IsVisibleInTree() && !_map.IsTravelAnimating && !_map.IsChangingView;

    private bool CanSaveHere => ShowingWorld ? !_submitting : CanLeavePersonalView;

    private void SaveNotice(string message)
    {
        if (ShowingWorld) sectWorld!.Notify(message);
        else NewActorNotice().Open(message, _map, characterCell!);
    }

    private void OpenSave()
    {
        if (_session == null || characterCell == null || saveOpen || !CanSaveHere) return;
        var expected = ShowingWorld ? null : _session.Snapshot;
        if (!_session.CanSave(expected))
        {
            SaveNotice(ShowingWorld ? "门下还有未处理的遭遇或战斗，暂时无法保存。" : "当前修士还有未完成的行动，暂时无法保存。");
            return;
        }
        saveOpen = true;
        saveSnapshot = expected;
        if (!ShowingWorld) PauseJourney();
        try
        {
            _hud.OpenSaveDialog(SaveMgr.ListSlots(GameBootstrap.SaveDirectory), _session.SaveSlot);
        }
        catch (Exception error)
        {
            CloseSave();
            SaveNotice($"无法打开存档列表：{error.Message}");
            GD.PushError(error.ToString());
        }
    }

    private void ConfirmSave()
    {
        // 窗口打开后状态也可能变化。只接受本次确认，不排队补写。
        if (!saveOpen || !_hud.SaveDialog.Visible || _session == null || characterCell == null || !CanSaveHere) return;
        string slot = _hud.SelectedSlot;
        if (slot.Length == 0)
        {
            _hud.ShowSaveMessage("请先输入存档名。");
            return;
        }
        _submitting = true;
        try
        {
            _session.Save(saveSnapshot, slot, overwrite: !_hud.NewSlot);
        }
        catch (Exception error)
        {
            _hud.ShowSaveMessage($"保存失败：{error.Message}");
            GD.PushError(error.ToString());
            return;
        }
        finally { _submitting = false; }

        CloseSave();
        SaveNotice($"已保存「{slot}」");
    }

    private void CloseSave()
    {
        if (!saveOpen || _submitting) return;
        var expected = saveSnapshot;
        saveOpen = false;
        saveSnapshot = null;
        _hud.SaveDialog.Hide();
        if (expected != null && ReferenceEquals(pausedJourney, expected) && _session?.CanSave(expected) == true)
            ScheduleNextWeek(expected);
        pausedJourney = null;
        ShowPendingStory();
    }

    private void OpenCharacterWindow(string key) => OpenWindow(key, null);

    // 人物菜单只在近景使用，修炼、探索和事件答复共用两种视角。
    private void OpenWindow(string key, BehaviorCard? action, StoryPrompt? prompt = null)
    {
        if (_session == null || characterCell == null || InputBlocked ||
            (action == null && prompt == null && !_map.InCharacterCell)) return;
        string path = key switch
        {
            "info" => "res://scenes/exploration/CharacterInfo.tscn",
            "zifu" => LoadoutPath,
            "practice" when action != null => "res://scenes/practice/practice_preparation.tscn",
            "heal" when action != null => "res://scenes/exploration/StoryDialog.tscn",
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
        PauseJourney();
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
                case StoryDialog healing when key == "heal" && action != null:
                    ShowHealingChoices(healing, action, _session.Snapshot);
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
            // 保留本次敌手。锁印等光环会影响对面，双方都要按正式摆位重算。
            characterWindow = combatPage;
            if (_session?.CurrentPlayer() is { } actor && combatOpponent != null &&
                ReferenceEquals(_session.Training?.Opponent, combatOpponent))
            {
                combatPage.RefreshSides(actor, combatOpponent);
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
        if (characterWindow is StoryDialog dialog && dialog == storyDialog) DetachStoryDialog(dialog);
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
        if (actor != null) ShowActorLook(actor);
        recruitment.Hide();
        GetNode<Control>("Hud").Show();
        _map.Show();
        Present(snapshot);
        ScheduleNextWeek(snapshot);
    }

    private void ShowActorLook(Npc actor)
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
        if (_session == null || InputBlocked) return;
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
        if (state.IsIdle && state.Candidates.Contains(tile)) Submit(state, tile);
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
        if (_session == null || InputBlocked || _session.Snapshot.NpcId != npcId) return;
        if (_hud.SelectCard(_session.Snapshot, cardId) is not { } selected) return;
        var definition = BehaviorCardDataMgr.Instance.Get(selected.DefineId);
        if (definition is not { IsBasicAction: true }) return;
        if (definition.BehaviorId == BehaviorMgr.PracticeId) OpenWindow("practice", selected);
        else if (definition.BehaviorId == BehaviorMgr.ExploreId) Explore(selected);
        else if (definition.BehaviorId == BehaviorMgr.HealId)
        {
            var (light, severe) = _hud.Cards!.SelectedHealWeeks;
            if (light > 0 && severe > 0) OpenWindow("heal", selected);
            else Heal(selected, _session.Snapshot, light > 0 ? 1 : severe > 0 ? 2 : 0);
        }
    }

    private void SetAutomatic(bool enabled)
    {
        if (_session == null || InputBlocked || _automatic == enabled) return;
        _automatic = enabled;
        var state = _session.Snapshot;
        _autoPaused = state.CanContinueJourney && !(state.Speed > 0);
        ScheduleNextWeek(state);
        Present(state);
    }

    private void ContinueManually()
    {
        if (!InputBlocked && !_automatic && _session?.Snapshot is { CanContinueJourney: true } state)
            Submit(state, null);
    }

    private void ScheduleNextWeek(ExplorationSnapshot state)
    {
        _weekTimer.Stop();
        _scheduledWeek = null;
        if (saveOpen || ShowingWorld || !_automatic || _autoPaused || !state.CanContinueJourney) return;

        // 每次只预约当前行程的下一周，给玩家留出查看进度、切到手动的时间。
        _scheduledWeek = state;
        _weekTimer.Start();
    }

    private void AdvanceScheduledWeek()
    {
        var expected = _scheduledWeek;
        _scheduledWeek = null;
        if (!InputBlocked && _automatic && expected != null && ReferenceEquals(expected, _session?.Snapshot))
            Submit(expected, null);
    }

    private void Submit(ExplorationSnapshot expected, TileId? destination)
    {
        if (_session == null || InputBlocked) return;
        _submitting = true;
        try
        {
            var state = destination is TileId target
                ? _session.StartMove(expected, target)
                : _session.ContinueMove(expected);
            // 预检拒绝、行程被改或本周无进展时停在现场，避免自动把世界刷过多个空周。
            // 核心已抵达或已故障时 CanContinueJourney 为 false，自然结束计时。
            _autoPaused = state.CanContinueJourney &&
                (!state.MadeTravelProgress || state.TargetTile != (destination ?? expected.TargetTile) || !(state.Speed > 0));
            ScheduleNextWeek(state);
            Present(state);
            GD.Print($"[Exploration] week={state.Date.ElapsedWeeks} npc={state.NpcId} tile={state.Position} action={state.PrimaryBehaviorId ?? "idle"} progress={state.Progress} {state.Message}");
        }
        finally { _submitting = false; }
    }

    /// <summary>离开本页只解除正式培养的绑定。返回首页时由宿主结束整局。</summary>
    public override void _ExitTree()
    {
        GetNode<Button>("%ReturnHome").Pressed -= GameBootstrap.OpenHome;
        ReleaseSession();
    }

    private void ReleaseSession()
    {
        DisconnectSectWorld();
        StopListeningForStories();
        ReleaseCharacterWindow();
        if (practicePage != null || combatPage != null || storyDialog != null)
        {
            // 离开时若仍在整备，连同隐藏的准备页一并释放。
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
            _hud.SaveGame.Pressed -= OpenSave;
            _hud.SaveDialog.Confirmed -= ConfirmSave;
            _hud.SaveDialog.Canceled -= CloseSave;
            saveOpen = false;
            saveSnapshot = null;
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
        if (_session?.PlayerSect != null) _session.LeaveTraining();
        else _session?.Dispose();
        _session = null;
    }
}
