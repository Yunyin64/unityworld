using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>个人劫缘池。主动与周期抽取共用同一次筛选及加权选择。</summary>
    public class KarmaPool
    {
        private readonly List<KarmaEntry> entries = [];

        /// <summary>登记一个带条件的条目。</summary>
        public void Add(KarmaEntry entry) => entries.Add(entry);

        /// <summary>按故事编号登记条目。</summary>
        public void Add(string storyId, float weight, List<StoryCondition>? conditions = null)
            => Add(new KarmaEntry(storyId, weight, conditions));

        /// <summary>先检查条目及故事的条件，再按正权重抽一次。返回命中条目，由调用方决定是否移出。</summary>
        internal KarmaEntry? TryTrigger(Rng rng, StoryContext ctx, Func<string, bool> canTrigger)
        {
            var candidates = new List<KarmaEntry>();
            float total = 0;
            foreach (var entry in entries)
            {
                if (!(entry.Weight > 0) || !float.IsFinite(entry.Weight) ||
                    !entry.Conditions.All(condition => condition.Evaluate(ctx)) || !canTrigger(entry.StoryId))
                    continue;
                candidates.Add(entry);
                total += entry.Weight;
            }
            if (candidates.Count == 0) return null;

            float roll = rng.Range(0f, total);
            foreach (var entry in candidates)
            {
                if (roll < entry.Weight) return entry;
                roll -= entry.Weight;
            }
            return candidates[^1]; // 浮点取整可能恰好落在总权重上。
        }

        /// <summary>判断是否已登记此故事。</summary>
        public bool Contains(string storyId) => entries.Any(entry => entry.StoryId == storyId);

        /// <summary>移除指定故事的所有条目。</summary>
        public void Remove(string storyId) => entries.RemoveAll(entry => entry.StoryId == storyId);

        /// <summary>当前条目总数。</summary>
        public int Count => entries.Count;

        /// <summary>清空劫缘池。</summary>
        public void Clear() => entries.Clear();
    }
}
