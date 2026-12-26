using UnityWorld.Game.Data;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    public sealed partial class Train
    {
        private bool EncounterInProgress => Opponent != null || StoryMgr.Instance.GetPending(Actor) != null;

        /// <summary>指定邻格发起行程，省略目标则继续行程。只有实际推进的一周才记时和练功。</summary>
        public NpcWeekResult? Move(WorldDate expected, TileId? destination = null)
        {
            var manager = NpcMgr.Instance;
            if (!IsActive || CurrentDate != expected || EncounterInProgress ||
                manager.PositionSystem.GetPosition(NpcId) is not { } position ||
                PlaneMgr.Instance.GetPlaneById(position.PlaneId) is not { } plane) return null;

            var after = expected.AfterWeeks(1);
            if (destination is TileId target && !manager.BehaviorSystem.TryStartMove(NpcId, target)) return null;
            var result = manager.BehaviorSystem.AdvanceConfirmedMove(plane, NpcId);
            if (result.Kind == "arrived" || result.Kind == "moving" && result.After.Progress > result.Before.Progress)
                AdvanceTo(after);
            return result;
        }

        /// <summary>用本人持有的基础探索卡主动抽取一次。没有命中时保留培养日期与使用次数。</summary>
        public (string? StoryId, string Issue) Explore(int cardId, WorldDate expected)
        {
            var manager = NpcMgr.Instance;
            if (!IsActive || !manager.BioSystem.GetData(NpcId).IsAlive)
                return (null, "当前修士不在培养中。");
            if (CurrentDate != expected) return (null, "培养日期已改变，请重新选择。");
            if (EncounterInProgress) return (null, "请先处理当前遭遇。");
            if (!manager.BehaviorSystem.IsIdle(NpcId)) return (null, "当前修士正忙，暂时无法探索。");

            var card = BehaviorMgr.Instance.GetCard(NpcId, cardId);
            var definition = card == null ? null : BehaviorCardDataMgr.Instance.Get(card.DefineId);
            if (definition is not { IsBasicAction: true, BehaviorId: ExploreBehavior.BehaviorIdConstant })
                return (null, "当前修士未持有这张探索卡。");
            if (definition.DurationWeeks <= 0) return (null, "探索卡缺少有效的耗时。");

            var after = expected.AfterWeeks(definition.DurationWeeks);
            return StoryMgr.Instance.TryDrawKarma(Actor, cardId, () =>
            {
                AdvanceTo(after);
                card.UsageCount++;
            });
        }
    }
}
