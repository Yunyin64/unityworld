using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 不需要主体 ID 的变量表。每个实例独立存储，可由全局管理器或单个局内角色持有。
    /// </summary>
    public class GlobalFlagBoard
    {
        // ── 内部数据 ──────────────────────────────────────────
        /// <summary>忽略键大小写的全局变量表</summary>
        private readonly Dictionary<string, object> _flags = new(StringComparer.OrdinalIgnoreCase);

        // ── 写操作 ────────────────────────────────────────────

        /// <summary>设置全局 Flag 值</summary>
        public void Set(string key, object value) => _flags[key] = value;

        /// <summary>移除全局 Flag</summary>
        public void Remove(string key) => _flags.Remove(key);

        /// <summary>清除所有全局 Flag</summary>
        public void ClearAll() => _flags.Clear();

        // ── 读操作 ────────────────────────────────────────────

        /// <summary>获取原始 object 值，不存在返回 null</summary>
        public object Get(string key) => _flags.TryGetValue(key, out var val) ? val : null;

        /// <summary>尝试以指定类型获取值，失败返回 defaultValue</summary>
        public T GetAs<T>(string key, T defaultValue = default!) => ConvertValue(Get(key), defaultValue);

        // 只有未设置的值使用默认值。类型错误由实际转换位置报出。
        internal static T ConvertValue<T>(object? raw, T defaultValue) =>
            raw == null ? defaultValue : raw is T typed ? typed : (T)Convert.ChangeType(raw, typeof(T));

        /// <summary>获取 bool 值（不存在返回 false）</summary>
        public bool GetBool(string key) => GetAs<bool>(key, false);

        /// <summary>获取 int 值（不存在返回 0）</summary>
        public int GetInt(string key) => GetAs<int>(key, 0);

        /// <summary>读取 long 类型的累计值，未设置时返回 0。</summary>
        public long GetLong(string key) => GetAs<long>(key, 0L);

        /// <summary>累加整数并返回本次写入后的值，供事件记录当时的累计数。</summary>
        public long AddLong(string key, long amount)
        {
            long total = checked(GetLong(key) + amount);
            Set(key, total);
            return total;
        }

        /// <summary>获取 float 值（不存在返回 0f）</summary>
        public float GetFloat(string key) => GetAs<float>(key, 0f);

        /// <summary>获取 string 值（不存在返回空字符串）</summary>
        public string GetString(string key) => GetAs<string>(key, "");

        /// <summary>检查全局 Flag 是否存在</summary>
        public bool Has(string key) => _flags.ContainsKey(key);

        /// <summary>获取所有全局 Flag（只读视图）</summary>
        public IReadOnlyDictionary<string, object> GetAll() => _flags;
    }
}
