using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI.Practice;

/// <summary>驱动已准备好的单人闭关。只推进局内 Tick，世界和角色由原探索会话持有。</summary>
internal sealed class PracticePlayback
{
    private readonly BattleSnapshotProjector projector = new();
    private readonly BattlePresentationPlayer presentation = new();
    private readonly StageNpc actor;
    private readonly string sessionId;
    private double pendingTicks;
    private long sequence;
    private int speedIndex = BattleObserverSession.DefaultSpeedIndex;

    internal PracticeStage Stage { get; }
    internal NpcSnapshot Latest { get; private set; } = null!;
    internal NpcSnapshot Display => presentation.DisplaySnapshot.Participants.FirstOrDefault() ?? Latest;
    internal IReadOnlyList<PresentationCue> Cues => presentation.ActiveCues;
    internal bool Paused { get; private set; }
    internal bool Skipping { get; private set; }
    internal double Speed => BattleObserverSession.PlaybackSpeeds[speedIndex];
    internal bool Complete => Stage.IsFinished && presentation.IsIdle;

    internal PracticePlayback(PracticeStage stage)
    {
        Stage = stage;
        actor = stage.GetParticipants().Values.Single();
        sessionId = $"practice/{actor.Id}/{stage.Soul.Guid}";
    }

    // 先移到舞台，再派发首次入场和补灵，避免第一轮发生在过场背后。
    internal void Start()
    {
        Stage.EnablePresentationRecording(true);
        Stage.PreStart();
        Stage.Start();
        projector.CaptureInitial(Stage);
        Capture();
    }

    internal void TogglePause() => Paused = !Paused;

    internal void NextSpeed() => speedIndex = (speedIndex + 1) % BattleObserverSession.PlaybackSpeeds.Count;

    internal void Skip()
    {
        // 只丢弃待播画面，继续当前副本的格子、随机序列、计分与消耗。
        Skipping = true;
        Paused = false;
        presentation.Cancel();
        Stage.EnablePresentationRecording(false);
    }

    // 同一 Tick 内的扫光由背包自己插值。只有数据更新或仍有飞行、施放表现时才需要重新提交。
    internal bool Advance(double delta)
    {
        if (Paused) return false;
        if (Skipping)
        {
            // 分帧跑完剩余逻辑，长闭关也不在点击回调中阻塞整段时间。
            for (int i = 0; i < 64 && !Stage.IsFinished; i++) Stage.Tick();
            Latest = projector.CopyNpc(actor);
            return true;
        }
        int previousTick = Stage.CurrentTick;
        pendingTicks += delta * Speed * BattleObserverSession.TicksPerSecond;
        for (int i = 0; i < 8 && pendingTicks >= 1 && !Stage.IsFinished; i++)
        {
            pendingTicks -= 1;
            Stage.Tick();
            Capture();
        }
        if (previousTick == Stage.CurrentTick && presentation.IsIdle) return false;
        presentation.Update(delta * Speed);
        return true;
    }

    private void Capture()
    {
        Latest = projector.CopyNpc(actor);
        var snapshot = new BattleSnapshot(Stage.CurrentTick, WorldTime.CurrentTick, Stage.TicksPerRow,
            Stage.IsFinished, [Latest], null, null) { MainPlayerId = actor.Id, CombatSeed = Stage.Soul.Guid };
        var events = Stage.DrainPresentationEvents();
        long first = events.Count == 0 ? sequence : events[0].Sequence;
        if (events.Count != 0) sequence = events[^1].Sequence;
        presentation.Submit(new BattlePresentationFrame(BattlePresentationFrame.CurrentSchemaVersion,
            sessionId, Stage.CurrentTick, Stage.CurrentTick == 0, snapshot, events, first, sequence), Speed);
    }
}
