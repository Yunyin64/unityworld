using UnityWorld.Game.Data;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    public sealed partial class Train
    {
        private bool EncounterInProgress => Opponent != null || Actor.CurrentStory != null;

        /// <summary>培养期直接结算的闭关疗伤行为标识。</summary>
        public const string HealBehaviorId = "Heal";

        /// <summary>从全部持有的单格常驻伤势中随机治好一张，返回被移除的实例编号。</summary>
        public (int? WoundId, string Issue) Heal(int cardId, WorldDate expected)
        {
            if (WorldMgr.IsSavingOrLoading) return (null, WorldMgr.SaveBusyMessage);
            var manager = NpcMgr.Instance;
            if (!IsActive || !manager.BioSystem.GetData(NpcId).IsAlive)
                return (null, "当前修士不在培养中。");
            if (CurrentDate != expected) return (null, "培养日期已改变，请重新选择。");
            if (EncounterInProgress) return (null, "请先处理当前遭遇。");
            if (!manager.BehaviorSystem.IsIdle(NpcId)) return (null, "当前修士正忙，暂时无法疗伤。");

            var card = BehaviorMgr.Instance.GetCard(NpcId, cardId);
            if (card == null || BehaviorCardDataMgr.Instance.Get(card.DefineId) is not
                { IsBasicAction: true, BehaviorId: HealBehaviorId } definition)
                return (null, "当前修士未持有这张闭关疗伤卡。");
            if (definition.DurationWeeks <= 0) return (null, "闭关疗伤卡缺少有效的耗时。");

            // 按持有实例抽取，待腾位伤势与已落位伤势权重相同，不要求配装能进战。
            var wounds = Actor.GetAllCards().Where(c => c.IsWound && c.IsResident && !c.IsTemp && c.GetSize() == 1).ToArray();
            if (wounds.Length == 0) return (null, "没有可治疗的单格伤势。");
            var after = expected.AfterWeeks(definition.DurationWeeks);
            var wound = wounds.Length == 1 ? wounds[0] : wounds[Actor.Soul.Random(0, wounds.Length)];
            AdvanceTo(after);
            Actor.RemoveCard(wound);
            card.UsageCount++;
            return (wound.Id, "");
        }

        /// <summary>指定邻格发起行程，省略目标则继续行程。只有实际推进的一周才记时和练功。</summary>
        public NpcWeekResult? Move(WorldDate expected, TileId? destination = null)
        {
            if (WorldMgr.IsSavingOrLoading) return null;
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
            if (WorldMgr.IsSavingOrLoading) return (null, WorldMgr.SaveBusyMessage);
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
