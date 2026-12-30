using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Save;

public static partial class SaveMgr
{
    internal static void ValidateTraining(IReadOnlyDictionary<int, TrainData> rows)
    {
        var world = current!.World;
        if (world.TrainId is int trainId && (!rows.TryGetValue(trainId, out var selected) || selected.NpcId != world.ActiveNpcId))
            throw new InvalidDataException($"TrainMgr 培养 {trainId} 与当前修士 {world.ActiveNpcId} 不匹配。");

        var actors = new HashSet<int>();
        var issued = world.IssuedIds.ToHashSet();
        foreach (var (id, data) in rows)
        {
            if (!issued.Contains(id) || NpcMgr.Instance.GetById(id) != null || CardMgr.Instance.GetById(id) != null ||
                SectMgr.Instance.GetById(id) != null || !actors.Add(data.NpcId) || NpcMgr.Instance.GetById(data.NpcId) == null)
                throw new InvalidDataException($"TrainMgr 培养 {id} 的编号或所属修士 {data.NpcId} 无效。");
            if (string.IsNullOrWhiteSpace(data.DefineId) || !TrainDefineMgr.Instance.Contains(data.DefineId))
                throw new InvalidDataException($"TrainMgr 培养 {id} 缺少定义「{data.DefineId}」。");
            if (TrainDefineMgr.Instance.Get(data.DefineId).OpeningStoryId !=
                NpcMgr.Instance.StorySystem.GetData(data.NpcId).KarmaPool.OpeningId)
                throw new InvalidDataException($"TrainMgr 培养 {id} 与修士 {data.NpcId} 的开局事件池不匹配。");
            if (data.StartWeek < 0 || data.CurrentWeek < data.StartWeek)
                throw new InvalidDataException($"TrainMgr 培养 {id} 的起止周 {data.StartWeek}、{data.CurrentWeek} 无效。");
            if (writing && TrainMgr.Instance.GetById(id).Opponent != null)
                throw new InvalidDataException($"培养 {id} 仍有未结束的迎战，不能保存临时对手。");
        }
        foreach (var npc in NpcMgr.Instance.GetAll())
            if (npc.StoryData.KarmaPool.OpeningId != null && !actors.Contains(npc.Id))
                throw new InvalidDataException($"修士 {npc.Id} 的开局事件池缺少所属培养。");
    }

    internal static void ValidateSchedule(StoryMgrData data)
    {
        if (data.CurrentTime < 0 || data.KarmaTimer < 0 || data.KarmaTriggerInterval < 0 ||
            data.LastEncounter is < 0 or long.MaxValue)
            throw new InvalidDataException("StoryMgr.Schedule 叙事时钟或遭遇计数无效。");
    }

    internal static void ValidateStoryQueues(Dictionary<int, SaveModel.NpcStoryRecord> rows, long lastEncounter)
    {
        var encounters = new HashSet<long>();
        var world = current!.World;
        var playerSect = SectMgr.Instance.GetById(world.PlayerSectId);
        foreach (var (npcId, row) in rows)
        {
            if (row.Waiting == null)
                throw new InvalidDataException($"修士 {npcId} 缺少故事队列。");
            // 没有当前绑定时也不能通过退出培养绕过待答检查。其他修士的队列仍照常保存。
            if ((row.Current != null || row.Waiting.Length != 0) &&
                (world.ActiveNpcId is int active ? npcId == active : playerSect?.HasMember(npcId) == true))
                throw new InvalidDataException($"修士 {npcId} 仍有待处理的玩家遭遇。");

            void Check(SaveModel.StoryRecord story, bool waiting)
            {
                if (story == null || story.Id <= 0 || story.Id > lastEncounter || !encounters.Add(story.Id))
                    throw new InvalidDataException($"修士 {npcId} 的遭遇编号 {story?.Id} 缺失、重复或超出计数。");
                string path = $"修士 {npcId} 故事 {story.DefineId}#{story.Id}";
                if (string.IsNullOrWhiteSpace(story.DefineId) || StoryDefineMgr.Instance.Get(story.DefineId) is not { } define ||
                    !Enum.IsDefined(story.Source) || story.Time < 0 || story.ActionCount < 0)
                    throw new InvalidDataException($"{path} 缺少定义或有效的触发记录。");
                if (story.CardId is int cardId && BehaviorMgr.Instance.GetCard(npcId, cardId) == null)
                    throw new InvalidDataException($"{path} 缺少来源行为卡 {cardId}。");
                if (waiting)
                {
                    if (story.VisibleOptions != null || story.ActionCount != 0)
                        throw new InvalidDataException($"{path} 排队时不应已有动作或答复。");
                    return;
                }
                if (define.IsHide || story.VisibleOptions is not { Length: > 0 } options ||
                    options.Distinct().Count() != options.Length || options.Any(id => !define.MergedOptionIds.Contains(id)))
                    throw new InvalidDataException($"{path} 不处于可恢复的待答阶段，或选项已失效。");
            }

            if (row.Current != null) Check(row.Current, false);
            foreach (var story in row.Waiting) Check(story, true);
        }
    }

    internal static void ValidateStoryPools(Dictionary<int, SaveModel.NpcStoryRecord> rows)
    {
        foreach (var (id, row) in rows)
        {
            string path = $"NpcMgr.StorySystem[{id}]";
            void CheckStory(string key)
            {
                if (string.IsNullOrWhiteSpace(key) || !StoryDefineMgr.Instance.Contains(key))
                    throw new InvalidDataException($"{path} 缺少故事定义「{key}」。");
            }

            var karma = row.Karma;
            if (row.Fate == null || karma?.Entries == null || (karma.OpeningId == null) != (karma.Drawn == null))
                throw new InvalidDataException($"{path} 缺少宿命或劫缘池数据。");
            var times = new HashSet<float>();
            foreach (var batch in row.Fate)
            {
                if (batch?.Stories == null || !times.Add(batch.Time))
                    throw new InvalidDataException($"{path} 宿命到期记录为空或时刻重复。");
                foreach (string key in batch.Stories) CheckStory(key);
            }
            if (karma.OpeningId != null) CheckStory(karma.OpeningId);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in karma.Drawn ?? [])
            {
                CheckStory(key);
                if (!seen.Add(key)) throw new InvalidDataException($"{path} 重复的已抽故事「{key}」。");
            }
            foreach (var entry in karma.Entries)
            {
                if (entry?.Conditions == null || entry.Conditions.Any(condition => condition == null ||
                    !Enum.IsDefined(condition.TargetType) || !Enum.IsDefined(condition.Operator)))
                    throw new InvalidDataException($"{path} 劫缘条件无效。");
                CheckStory(entry.StoryId);
                if (karma.Drawn != null && !seen.Add(entry.StoryId))
                    throw new InvalidDataException($"{path} 有限池故事「{entry.StoryId}」重复或已经抽取。");
            }
        }
    }
}
