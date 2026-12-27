using UnityWorld.Core;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>个人劫缘池。主动与周期抽取共用同一次筛选及加权选择。</summary>
    public class KarmaPool
    {
        private readonly List<KarmaEntry> entries = [];
        private string? openingId;
        private HashSet<string>? drawn;
        internal string? OpeningId => openingId;

        // 只有开局指定的这轮培养不放回。离开时仍保留后来加入且尚未抽到的普通事件。
        internal void BeginTraining(string firstStoryId)
        {
            openingId = firstStoryId;
            drawn = [];
            Add(firstStoryId, 1);
        }

        internal void EndTraining()
        {
            if (openingId != null) Remove(openingId);
            openingId = null;
            drawn = null;
        }

        /// <summary>登记一个带条件的条目。</summary>
        public void Add(KarmaEntry entry)
        {
            if (drawn != null && (drawn.Contains(entry.StoryId) || Contains(entry.StoryId))) return;
            entries.Add(entry);
        }

        /// <summary>按故事编号登记条目。</summary>
        public void Add(string storyId, float weight, List<StoryCondition>? conditions = null)
            => Add(new KarmaEntry(storyId, weight, conditions));

        /// <summary>先检查条目及故事的条件，再按正权重抽一次。有限池只消费命中的故事。</summary>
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
            var selected = candidates[^1]; // 浮点取整可能恰好落在总权重上。
            foreach (var entry in candidates)
            {
                if (roll < entry.Weight)
                {
                    selected = entry;
                    break;
                }
                roll -= entry.Weight;
            }
            if (drawn != null)
            {
                drawn.Add(selected.StoryId);
                Remove(selected.StoryId);
            }
            return selected;
        }

        /// <summary>判断是否已登记此故事。</summary>
        public bool Contains(string storyId) => entries.Any(entry => entry.StoryId == storyId);

        /// <summary>移除指定故事的所有条目。</summary>
        public void Remove(string storyId) => entries.RemoveAll(entry => entry.StoryId == storyId);

        /// <summary>当前条目总数。</summary>
        public int Count => entries.Count;

        /// <summary>清空劫缘池。</summary>
        public void Clear() => entries.Clear();

        // Drawn 为空集合表示有限池还没抽过，null 表示普通可重复抽取的池。
        internal SaveModel.KarmaRecord Capture() =>
            new([.. entries], openingId, drawn?.Order(StringComparer.Ordinal).ToArray());

        internal static KarmaPool Restore(SaveModel.KarmaRecord row)
        {
            var pool = new KarmaPool { openingId = row.OpeningId, drawn = row.Drawn?.ToHashSet(StringComparer.Ordinal) };
            pool.entries.AddRange(row.Entries);
            return pool;
        }

        internal KarmaPool Clone()
        {
            var copy = new KarmaPool { openingId = openingId, drawn = drawn == null ? null : [.. drawn] };
            foreach (var entry in entries)
                copy.entries.Add(new KarmaEntry(entry.StoryId, entry.Weight, entry.Conditions.Select(c => c.Clone()).ToList()));
            return copy;
        }
    }
}
