using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>个人宿命池。按到期时间排序，同一时刻的事件按登记顺序依次发生。</summary>
    public class FatePool
    {
        private readonly SortedDictionary<float, List<string>> entries = new();

        /// <summary>登记一次定时事件，允许同时发生多次相同的故事。</summary>
        public void Add(float triggerTime, string storyId)
        {
            if (!entries.TryGetValue(triggerTime, out var list))
            {
                list = [];
                entries.Add(triggerTime, list);
            }
            list.Add(storyId);
        }

        internal bool HasDue(float time) => entries.Count > 0 && entries.First().Key <= time;

        // 先取走已到期的批次。故事动作新安排的宿命留给下次调度。
        internal IEnumerable<string> TakeDue(float currentTime)
        {
            var due = entries.TakeWhile(pair => pair.Key <= currentTime).ToArray();
            foreach (var (time, _) in due) entries.Remove(time);
            return due.SelectMany(pair => pair.Value);
        }

        /// <summary>尚未到期的事件总数。</summary>
        public int Count => entries.Values.Sum(list => list.Count);

        /// <summary>清空全部宿命。</summary>
        public void Clear() => entries.Clear();

        // 同一时刻允许同一故事出现多次，必须保留列表原序。
        internal SaveModel.FateRecord[] Capture() =>
            entries.Select(pair => new SaveModel.FateRecord(pair.Key, [.. pair.Value])).ToArray();

        internal static FatePool Restore(SaveModel.FateRecord[] rows)
        {
            var pool = new FatePool();
            foreach (var row in rows) pool.entries.Add(row.Time, [.. row.Stories]);
            return pool;
        }

        internal FatePool Clone()
        {
            var copy = new FatePool();
            foreach (var (time, ids) in entries) copy.entries.Add(time, [.. ids]);
            return copy;
        }
    }
}
