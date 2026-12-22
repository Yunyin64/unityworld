using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Xianxia.Client.Battle;
using Xianxia.Client.BattleWindows;

namespace Xianxia.Client.UI;

/// <summary>观察宿主只组合会话、播放器、视图及验证驱动；不持有核心实体。</summary>
public partial class BattleObserverView : Control
{
    private readonly BattleObserverSession _session = new();
    private readonly BattlePresentationPlayer _player = new();
    private ObserverBattleLayout? _layout;
    private ObserverSessionOutput? _output;
    private ObserverVerificationDriver? _verification;
    private string? _viewError;
    private bool _quitting;
    private bool _fixture;
    private string? _dataRoot;

    public override void _Ready()
    {
        if (_source == null && GameBootstrap.CurrentMode != ClientHostMode.Observer) return;
        try
        {
            _layout = new ObserverBattleLayout(this,
                () => ControlSession("play"), () => ControlSession("pause"), () => ControlSession("step"),
                () => RestartObserver(false), ChangePlaybackSpeed);
            if (_source == null && int.TryParse(ObserverSessionOutput.Argument("--observer-speed-index="),
                NumberStyles.None, CultureInfo.InvariantCulture, out int speedIndex) &&
                speedIndex < BattleObserverSession.PlaybackSpeeds.Count)
                ChangePlaybackSpeed(_layout.SetPlaybackSpeed(speedIndex));
            _layout.Return.Visible = _source != null;
            if (_source != null)
            {
                _layout.Return.Pressed += CloseEmbedded;
                _layout.Restart.TooltipText = "保留当前窗口和调用页面，用原案例重开战斗。";
                BeginEmbedded(_inputPath!);
                return;
            }
            _output = new ObserverSessionOutput();
            _output.Attach(_session);
            _player.AnimationsEnabled = !OS.GetCmdlineUserArgs().Contains("--observer-no-animations");
            // 每个 Tick 都交付，不能只在 Update 后读取最后一帧。
            _session.PresentationCommitted += SubmitFrame;
            var battleCase = BattleCaseInput.Load(OS.GetCmdlineUserArgs(), BattleLauncher.CatalogPath);
            string dataRoot = ObserverSessionOutput.Argument("--observer-data-root=") ?? (OS.HasFeature("editor")
                ? ProjectSettings.GlobalizePath("res://UnityWorld")
                : Path.GetDirectoryName(OS.GetExecutablePath())!);
            _dataRoot = Path.GetFullPath(dataRoot);
            _session.Initialize(battleCase, dataRoot, GameBootstrap.Assets.Catalog, GameBootstrap.Assets.Appearance(dataRoot),
                GameBootstrap.Assets.AppearanceFingerprint(dataRoot));
            _output.SaveInput(_session.Case);
            if (_session.Diagnostic != null) throw new InvalidOperationException(_session.Diagnostic);
            Refresh();
            if (ObserverSessionOutput.Argument("--observer-presentation-fixture=") is { } fixtureDirectory)
            {
                _fixture = true;
                _ = new ObserverPresentationFixture(this, _layout, _player, fixtureDirectory).Run();
                return;
            }
            _verification = new ObserverVerificationDriver(this, _session, _player, _layout, _output);
            GD.Print($"[BattleObserver] ready case={_session.Case.Id} tick={_session.CurrentSnapshot.Tick} data={_session.DataFingerprint} logs={_output.SessionDirectory}");
        }
        catch (Exception exception) { ShowFailure(exception); }
    }

    private void SubmitFrame(BattlePresentationFrame frame)
    {
        _player.Submit(frame, _session.PlaybackSpeed);
        _session.WaitingForCloseUp = _player.HasPendingCloseUp;
    }

    public override void _Process(double delta)
    {
        if (_quitting || _fixture || _layout == null || _viewError != null) return;
        try
        {
            if (_source != null) UpdateEmbedded();
            else _session.Update(delta);
            if (_viewError != null) return;
            // 暂停或正常结束只停逻辑；已经交付的表现继续走客户端时钟。
            _player.Update(delta * _layout.PlaybackSpeed);
            // 同 Tick 的最后一个特写回场后再走下一步。飘字、灵元和普通直击不用等。
            if (DisplayedSession?.WaitingForCloseUp == true && !_player.HasPendingCloseUp)
            {
                if (_remote != null) _remote.FinishCloseUp();
                else _session.WaitingForCloseUp = false;
            }
            Refresh();
            _verification?.Update(delta);
        }
        catch (Exception exception) { ShowFailure(exception); }
    }

    /// <summary>选档只影响会话和演出的现实时间进度。</summary>
    private void ChangePlaybackSpeed(int index)
    {
        _session.PlaybackSpeed = BattleObserverSession.PlaybackSpeeds[index];
        _remote?.SetPlaybackSpeed(index);
    }

    private void Refresh()
    {
        if (_source != null)
        {
            if (_remote != null && _replacement == null && _viewError == null)
                _layout?.Submit(_remote, _player, _remote.Directory, _dataRoot!);
            return;
        }
        if (_layout == null || _output == null) return;
        _layout.Submit(_session, _player, _output.SessionDirectory, _dataRoot!);
        _output.AppendRecords(_session);
    }

    internal void RefreshForFixture() => Refresh();

    internal void RestartObserver(bool verification)
    {
        if (_source != null)
        {
            if (_replacement != null || _quitting) return;
            try
            {
                _remote?.Command("pause", true);
                string frozenPath = _remote == null ? _inputPath! :
                    BattleCaseInput.Write(_remote.Case, ProjectSettings.GlobalizePath("user://BattleInputs"));
                BeginEmbedded(frozenPath);
            }
            catch (Exception error) { ShowFailure(error); }
            return;
        }
        _session.Pause();
        Refresh();
        try
        {
            if (_output == null || _dataRoot == null) throw new InvalidOperationException("观察器尚未取得完整输入，不能重开。");
            var frozen = _session.Case.Copy();
            BattleCaseFactory.Validate(frozen);
            string restartPath = Path.Combine(_output.SessionDirectory, "restart-input.json");
            File.WriteAllText(restartPath, frozen.ToJson(), new UTF8Encoding(false));
            var args = BattleLauncher.ObserverArguments(restartPath, _dataRoot);
            if (!_player.AnimationsEnabled) args.Add("--observer-no-animations");
            if (_layout is { } layout && layout.PlaybackSpeedIndex != BattleObserverSession.DefaultSpeedIndex)
                args.Add("--observer-speed-index=" + layout.PlaybackSpeedIndex.ToString(CultureInfo.InvariantCulture));
            if (verification && _output != null)
            {
                args.Add("--observer-verify=" + _output.VerifyDirectory);
                args.Add("--observer-mode=" + _output.VerifyMode);
                args.Add("--observer-run=" + (_output.RunIndex + 1));
                args.Add("--observer-restarts=" + (_output.Restarts - 1));
            }
            int pid = OS.CreateProcess(OS.GetExecutablePath(), args.ToArray());
            if (pid <= 0) throw new InvalidOperationException("新游戏进程创建失败，旧窗口保留且暂停。");
            GD.Print($"[BattleObserver] restart requested pid={pid} case={_session.Case.Id}");
            StopForVerification();
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            if (_layout == null) return;
            _layout.Status.Text = "重开失败，旧会话已暂停：" + exception.Message;
            _layout.Status.TooltipText = exception.ToString();
        }
    }

    internal void StopForVerification()
    {
        _quitting = true;
        _player.Cancel();
        _session.Dispose();
    }

    internal void ShowFailure(Exception exception)
    {
        _viewError ??= exception.ToString();
        _session.Pause();
        GD.PushError($"[BattleObserver] {exception}");
        if (_layout != null)
        {
            if (_source != null) _layout.Restart.Disabled = false;
            _layout.Status.Text = "观察器初始化/运行失败：" + exception.Message;
            _layout.Status.TooltipText = exception.ToString();
            _layout.Play.Disabled = _layout.Pause.Disabled = _layout.Step.Disabled = true;
        }
        if (_output != null) File.WriteAllText(Path.Combine(_output.SessionDirectory, "failure.txt"), exception.ToString());
        if (_layout != null && ObserverSessionOutput.Argument("--observer-error-capture=") is { } path)
            _ = ObserverVerificationDriver.CaptureFailure(this, _layout, path, _viewError);
    }

    public override void _ExitTree()
    {
        _quitting = true;
        _session.PresentationCommitted -= SubmitFrame;
        _player.Cancel();
        _session.Dispose();
        _output?.Dispose();
        ReleaseEmbedded();
    }
}
