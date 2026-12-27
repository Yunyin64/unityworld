using UnityWorld.Game.Save;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain;

public partial class NpcSystemBehavior
{
    private Dictionary<int, SaveModel.BehaviorRecord> pendingBehaviors = [];

    internal void Save(int[] ids)
    {
        SaveMgr.Write(nameof(NpcMgr), nameof(NpcMgr.BehaviorSystem), ids.ToDictionary(id => id, id =>
        {
            var data = GetData(id);
            return new SaveModel.BehaviorRecord(data.PrimaryBehavior == null ? null : Capture(data.PrimaryBehavior),
                data.SecondaryBehaviors.Select(Capture).ToArray());
        }));
    }

    private static SaveModel.ActionRecord Capture(BehaviorBase action)
    {
        var route = action is MoveBehavior { IsWeeklyManaged: true } move ? move : null;
        var entries = action.StoryEntries.Select(entry => new SaveModel.TriggerRecord(entry.StoryId,
            entry.StoryTags, entry.Trigger, entry.Chance, entry.Delay, entry.HasTriggered)).ToArray();
        return new SaveModel.ActionRecord(action.BehaviorId, action.IsWeeklyManaged, action.PlaneId, action.FromTile,
            route?.TargetTile, route?.Progress ?? 0, route?.ProcessedWeeks ?? 0,
            float.IsPositiveInfinity(action.Duration) ? null : action.Duration, action.ElapsedTime, action.UsesRandom, entries);
    }

    internal void Load(IReadOnlySet<int> ids)
    {
        pendingBehaviors = SaveMgr.ReadTable<SaveModel.BehaviorRecord>(nameof(NpcMgr), nameof(NpcMgr.BehaviorSystem), ids);
    }

    internal void Restore(Npc npc, NpcPositionData position)
    {
        var data = pendingBehaviors[npc.Id];
        SaveMgr.ValidateBehavior(npc.Id, position, data);
        Register(npc, new NpcBehaviorData
        {
            PrimaryBehavior = data.Primary == null ? null : RestoreAction(npc.Id, data.Primary),
            SecondaryBehaviors = data.Secondary.Select(row => RestoreAction(npc.Id, row)).ToList()
        });
        pendingBehaviors.Remove(npc.Id);
    }

    private static BehaviorBase RestoreAction(int id, SaveModel.ActionRecord row)
    {
        var entries = row.Entries.Select(entry => new BehaviorStoryEntry(entry.StoryId, entry.Tags, entry.Trigger,
            entry.Chance, entry.Delay) { HasTriggered = entry.HasTriggered }).ToList();
        BehaviorBase action = row switch
        {
            { Weekly: true, BehaviorId: Move } => new MoveBehavior(row.PlaneId, row.From, row.Target!.Value,
                row.Progress, row.ProcessedWeeks),
            { Weekly: true, BehaviorId: Work } => new WorkBehavior(row.PlaneId, row.From),
            { Weekly: true, BehaviorId: Explore } => new ExploreBehavior(row.PlaneId, row.From),
            _ => BehaviorMgr.Instance.Create(row.BehaviorId, row.Duration ?? float.PositiveInfinity, entries,
                row.UsesRandom ? WorldTime.NewRandom() : null)
        };
        if (row.Weekly) action.StoryEntries.AddRange(entries);
        action.Ownerint = id;
        action.RestoreElapsed(row.Elapsed);
        return action;
    }
}
