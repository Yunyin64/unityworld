using UnityWorld.Core;

namespace UnityWorld.Game.Domain;

public partial class NpcSystemBehavior
{
    /// <summary>按当前行为的触发时机处理故事。定时规则每次行动只触发一次。</summary>
    private static void Trigger(int npcId, BehaviorData action, BehaviorStoryTrigger timing, float elapsed = 0)
    {
        foreach (var entry in action.StoryEntries)
        {
            if (entry.Trigger != timing) continue;
            if (timing == BehaviorStoryTrigger.OnTimer)
            {
                if (entry.HasTriggered || elapsed < entry.Delay) continue;
                // 故事可以同步触发其他行为。发出前先标记本次计时已消费。
                entry.HasTriggered = true;
            }
            if (timing == BehaviorStoryTrigger.OnTick && entry.Chance < 1 && action.Random is { } rng &&
                rng.Range(0f, 1f) >= entry.Chance) continue;

            var npc = NpcMgr.Instance.GetById(npcId);
            if (!string.IsNullOrEmpty(entry.StoryId))
                StoryMgr.Instance.TriggerStory(entry.StoryId, npc, StoryPoolSource.Will, action.Random);
            else if (entry.StoryTags.Count > 0)
                StoryMgr.Instance.TriggerStoryByTags(entry.StoryTags, npc, StoryPoolSource.Will, action.Random);
        }
    }
}
