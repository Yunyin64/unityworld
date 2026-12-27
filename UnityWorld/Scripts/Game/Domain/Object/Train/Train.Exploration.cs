using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    public sealed partial class Train
    {
        internal bool EncounterInProgress => Opponent != null || Actor.CurrentStory != null;

        /// <summary>按所选格数治疗一张常驻伤势。仅有一种疗程时可直接提交。</summary>
        public (int? WoundId, string Issue) Heal(int cardId, WorldDate expected, int? size = null)
            => HealthMgr.Instance.TryHeal(this, cardId, expected, size);

        /// <summary>指定邻格发起行程，省略目标则继续。只有实际走出距离才记时、练功并返回成功。</summary>
        public bool Move(WorldDate expected, TileId? destination = null)
        {
            var manager = NpcMgr.Instance;
            if (WorldMgr.IsSavingOrLoading || !IsActive || CurrentDate != expected || EncounterInProgress ||
                manager.PositionSystem.GetPosition(NpcId) is not { } position ||
                PlaneMgr.Instance.GetPlaneById(position.PlaneId) is not { } plane) return false;

            var after = expected.AfterWeeks(1);
            if (destination is TileId target && !manager.BehaviorSystem.TryStartMove(NpcId, target)) return false;
            if (!manager.BehaviorSystem.AdvanceAction(plane, NpcId, worldWeek: null)) return false;
            AdvanceTo(after);
            return true;
        }

        /// <summary>用本人持有的基础探索卡主动抽取一次。没有命中时保留培养日期与使用次数。</summary>
        public (string? StoryId, string Issue) Explore(int cardId, WorldDate expected)
        {
            var actions = BehaviorMgr.Instance;
            var (card, definition, issue) = actions.PrepareTrainingCard(this, cardId, expected, BehaviorMgr.ExploreId, "探索");
            if (card == null) return (null, issue);
            if (definition!.DurationWeeks <= 0) return (null, "探索卡缺少有效的耗时。");
            var after = expected.AfterWeeks(definition.DurationWeeks);
            return StoryMgr.Instance.TryDrawKarma(Actor, cardId, () => actions.CommitBasic(card, this, after));
        }
    }
}
