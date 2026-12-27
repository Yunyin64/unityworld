using System.Collections.Generic;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI.Practice;

/// <summary>一次闭关已提交的结果和逐 Tick 记录。播完即可释放，不持有局内角色或卡牌。</summary>
internal sealed record PracticeReplay(PracticeResult Result, bool HasRealm, IReadOnlyList<PracticeReplayFrame> Frames)
{
    internal static (PracticeReplay? Replay, string Issue) Run(Npc actor, int cardId)
    {
        var projector = new BattleSnapshotProjector();
        var frames = new List<PracticeReplayFrame>();
        string sessionId = "";
        long sequence = 0;

        void Capture(PracticeStage stage)
        {
            bool opening = stage.CurrentTick == 0;
            if (opening)
            {
                projector.CaptureInitial(stage);
                sessionId = $"practice/{actor.Id}/{stage.Soul.Guid}";
            }

            // 空事件的 Tick 也要记录扫描位置和已完成周数，不能拿收功总数倒推途中收益。
            var npc = projector.CopyNpc(stage.GetParticipants()[actor.Id]);
            var snapshot = new BattleSnapshot(stage.CurrentTick, WorldTime.CurrentTick, stage.TicksPerRow,
                stage.IsFinished, [npc], null, null) { MainPlayerId = actor.Id, CombatSeed = stage.Soul.Guid };
            var events = stage.DrainPresentationEvents();
            long first = events.Count == 0 ? sequence : events[0].Sequence;
            if (events.Count != 0) sequence = events[^1].Sequence;
            var frame = new BattlePresentationFrame(BattlePresentationFrame.CurrentSchemaVersion,
                sessionId, stage.CurrentTick, opening, snapshot, events, first, sequence);
            frames.Add(new(frame, stage.CompletedWeeks, stage.BasePoints, stage.OperationPoints, stage.StoppedBySp));
        }

        var (result, issue) = CultivationMgr.Instance.RunPractice(actor, cardId, Capture);
        if (result == null) return (null, issue);
        return (new PracticeReplay(result, actor.PracticeData.CurrentRealm != null, frames.AsReadOnly()), "");
    }
}

internal sealed record PracticeReplayFrame(BattlePresentationFrame Presentation, int CompletedWeeks,
    long BasePoints, long OperationPoints, bool StoppedBySp);
