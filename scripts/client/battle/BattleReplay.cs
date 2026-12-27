using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace Xianxia.Client.Battle;

/// <summary>返回地图所需的战果。掉落只记录本次发放的定义 ID，不引用临时角色或物品实例。</summary>
internal sealed record BattleOutcome(string PlayerName, string OpponentName, CombatTeam Winner,
    IReadOnlyList<StageWoundResult> Wounds, IReadOnlyList<string> Drops);

/// <summary>正式战斗先完整结算。回放只读取值快照，战报也只揭示到当前画面。</summary>
internal sealed class BattleReplay
{
    private readonly IReadOnlyList<BattlePresentationFrame> frames;
    private readonly IReadOnlyList<BattleRecord> records;
    private readonly List<BattleRecord> visibleRecords = new();
    private int index;
    private double pendingTicks;

    internal BattleOutcome Outcome { get; }
    internal BattlePresentationPlayer Player { get; } = new();
    internal BattleSnapshot Snapshot => frames[index].Snapshot;
    internal IReadOnlyList<BattleRecord> VisibleRecords => visibleRecords;
    internal bool Paused { get; set; }
    internal bool Complete => Snapshot.IsFinished && Player.IsIdle;

    private BattleReplay(BattleOutcome outcome, IReadOnlyList<BattlePresentationFrame> frames,
        IReadOnlyList<BattleRecord> records)
    {
        Outcome = outcome;
        this.frames = frames;
        this.records = records;
    }

    internal static (BattleReplay? Replay, string Issue) Run(Train train, Npc opponent)
    {
        int playerId = train.NpcId;
        var order = Array.AsReadOnly(new[] { playerId, opponent.Id });
        var frames = new List<BattlePresentationFrame>();
        var projector = new BattleSnapshotProjector();
        BattleRecordCollector? log = null;
        string sessionId = "";

        void Capture(CombatStage stage)
        {
            if (stage.CurrentTick == 0)
            {
                sessionId = $"combat/{playerId}/{stage.Soul.Guid}";
                projector.CaptureInitial(stage);
                log = new BattleRecordCollector(stage);
                log.Subscribe();
            }
            log!.FlushTrace();
            if (log.Error != null) throw new InvalidOperationException(log.Error);
            var result = stage.IsFinished ? BattleSnapshotProjector.CopyResult(stage.GetResult()) : null;
            var snapshot = projector.CopyCombat(stage, playerId, order, result, null);
            frames.Add(projector.TakeCombatFrame(stage, snapshot, sessionId));
        }

        try
        {
            var (result, drops, issue) = train.StartCombat(opponent, Capture);
            if (result == null) return (null, issue);

            // 此时对手已经注销。姓名、卡面和外观全部以开场记录为准。
            var roster = frames[0].Snapshot.Participants;
            var self = result.Get<List<CombatantResult>>("Combatants").Single(npc => npc.NpcId == playerId);
            var outcome = new BattleOutcome(roster.Single(n => n.Id == playerId).Name,
                roster.Single(n => n.Id == order[1]).Name, result.GetValue<CombatTeam>("WinnerTeam"), self.GainedWounds, drops);
            return (new BattleReplay(outcome, frames.AsReadOnly(), log!.Records), "");
        }
        finally { log?.Dispose(); }
    }

    // 宿主先保存结果，再让舞台播放首帧。首帧演出异常也不能丢失正式战果。
    internal void Start() => Submit(1);

    private void Submit(double speed)
    {
        Player.Submit(frames[index], speed);
        while (visibleRecords.Count < records.Count && records[visibleRecords.Count].Tick <= Snapshot.Tick)
            visibleRecords.Add(records[visibleRecords.Count]);
    }

    internal void Advance(double delta, double speed)
    {
        if (Paused || Complete) return;
        // 特写占用表现时间。回到远景后从下一帧继续，不能补播镜头内积压的 Tick。
        if (!Player.HasPendingCloseUp && !Snapshot.IsFinished)
        {
            pendingTicks += delta * speed * BattleObserverSession.TicksPerSecond;
            while (pendingTicks >= 1 && !Snapshot.IsFinished)
            {
                pendingTicks--;
                index++;
                Submit(speed);
                if (!Player.HasPendingCloseUp) continue;
                pendingTicks = 0;
                break;
            }
        }
        Player.Update(delta * speed);
    }

    internal void Skip()
    {
        Player.Cancel();
        index = frames.Count - 1;
        Paused = false;
    }
}
