using Godot;
using System;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

/// <summary>正式战斗使用已有舞台节点，只绑定本次记录，不启动观察器或另一个世界。</summary>
public partial class CombatReplayView : Control
{
    private ObserverBattleLayout layout = null!;
    private BattleReplay? replay;
    private Button pause = null!, speed = null!;
    private string dataRoot = "";
    private double ending;

    internal event Action? Finished;
    internal BattleReplay? Replay => replay;

    internal void Begin(BattleReplay recording)
    {
        replay = recording;
        dataRoot = GameBootstrap.ResolveDataRoot();
        layout = new ObserverBattleLayout(this);
        foreach (string part in new[] { "Header", "CaseName", "ObserverTitle", "Playback", "Status" })
            layout.Canvas.GetNode<Control>(part).Hide();
        layout.FieldScroll.OffsetTop = 84;
        MoveChild(GetNode<Control>("History"), -1);
        pause = GetNode<Button>("ReplayControls/Pause");
        speed = GetNode<Button>("ReplayControls/Speed");
        pause.Pressed += TogglePause;
        speed.Pressed += ChangeSpeed;
        GetNode<Button>("ReplayControls/Skip").Pressed += Skip;
        pause.GrabFocus();
        recording.Start();
        Present();
    }

    private void ChangeSpeed()
    {
        int index = (layout.PlaybackSpeedIndex + 1) % BattleObserverSession.PlaybackSpeeds.Count;
        layout.SetPlaybackSpeed(index);
        speed.Text = layout.PlaybackSpeed == .5 ? "×1/2" : $"×{layout.PlaybackSpeed:0}";
    }

    private void TogglePause()
    {
        if (replay == null) return;
        replay.Paused = !replay.Paused;
        pause.Text = replay.Paused ? "继续" : "暂停";
        Present();
    }

    private void Skip()
    {
        if (replay == null) return;
        replay.Skip();
        Leave();
    }

    /// <summary>只推进回放时间，等最后一次交手和收势完成后自动返回。</summary>
    public override void _Process(double delta)
    {
        if (replay == null) return;
        try
        {
            if (!layout.Log.IsExpanded && !replay.Paused)
            {
                if (replay.Complete)
                {
                    // 败退动作在最后一个效果退场后还有一小段收势。
                    replay.Player.Update(delta);
                    ending += delta;
                }
                else replay.Advance(delta, layout.PlaybackSpeed);
            }
            Present();
        }
        catch (Exception error)
        {
            // 结果已提交。演出失败也只退出一次，不重试战斗。
            GD.PushError(error.ToString());
            Leave();
            return;
        }
        if (ending >= .8) Leave();
    }

    private void Present()
    {
        var run = replay!;
        bool playing = !run.Paused && !layout.Log.IsExpanded;
        layout.SubmitStage(run.Snapshot, run.Player, playing, run.Snapshot.CombatSeed, run.VisibleRecords, dataRoot);
        if (!playing) layout.Canvas.GetNode<ObserverArena>("Arena").PresentationFrozen = true;
    }

    /// <summary>保留战报的关闭优先级，回放期间按 Esc 切换暂停。</summary>
    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (replay == null || input is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
        GetViewport().SetInputAsHandled();
        if (layout.Log.IsExpanded) layout.Log.CloseButton.EmitSignal(Button.SignalName.Pressed);
        else TogglePause();
    }

    private void Leave()
    {
        if (replay == null) return;
        replay = null;
        SetProcess(false);
        Finished?.Invoke();
    }
}
