using System.Collections.Generic;
using System.Linq;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI.Practice;

/// <summary>只推进已录制的画面。回放不再访问闭关副本或世界中的修士。</summary>
internal sealed class PracticePlayback
{
    private readonly BattlePresentationPlayer presentation = new();
    private int index;
    private double pendingTicks;
    private int speedIndex = BattleObserverSession.DefaultSpeedIndex;

    internal PracticeReplay Replay { get; }
    internal PracticeReplayFrame Current => Replay.Frames[index];
    internal BattleSnapshot Snapshot => Current.Presentation.Snapshot;
    internal NpcSnapshot Display => presentation.DisplaySnapshot.Participants.FirstOrDefault() ?? Snapshot.Participants[0];
    internal IReadOnlyList<PresentationCue> Cues => presentation.ActiveCues;
    internal bool Paused { get; private set; }
    internal double Speed => BattleObserverSession.PlaybackSpeeds[speedIndex];
    internal bool Complete => Snapshot.IsFinished && presentation.IsIdle;

    internal PracticePlayback(PracticeReplay replay) => Replay = replay;

    // 背包移到舞台后才显示开场补灵。
    internal void Start() => presentation.Submit(Current.Presentation, Speed);

    internal void TogglePause() => Paused = !Paused;

    internal void NextSpeed() => speedIndex = (speedIndex + 1) % BattleObserverSession.PlaybackSpeeds.Count;

    internal void Skip()
    {
        // 清空未播动画后直接显示末帧，暂停中也可以跳过。
        presentation.Cancel();
        index = Replay.Frames.Count - 1;
        Paused = false;
    }

    // 同一 Tick 内的扫光由背包自己插值。只有数据更新或仍有飞行、施放表现时才需要重新提交。
    internal bool Advance(double delta)
    {
        if (Paused || Complete) return false;
        int previous = index;
        pendingTicks += delta * Speed * BattleObserverSession.TicksPerSecond;
        for (int i = 0; i < 8 && pendingTicks >= 1 && !Snapshot.IsFinished; i++)
        {
            pendingTicks -= 1;
            index++;
            presentation.Submit(Current.Presentation, Speed);
        }
        if (previous == index && presentation.IsIdle) return false;
        presentation.Update(delta * Speed);
        return true;
    }
}
