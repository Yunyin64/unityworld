using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>按组织实例编号登记一类数据，读档期间的待恢复表与当前登记表分开。</summary>
    public abstract class SectSystemBase<T> : ISystemBase<Sect>, ISaveTable where T : IDomainDataBase
    {
        private readonly Dictionary<int, T> data = [];

        /// <summary>本系统已登记的组织数。</summary>
        public int RegisteredCount => data.Count;

        /// <summary>判断指定组织是否已登记。</summary>
        public bool Contains(int sectId) => data.ContainsKey(sectId);

        /// <summary>读取指定组织在本系统中的数据。</summary>
        public T GetData(int sectId) => data[sectId];

        internal void Register(Sect sect, T value) => data.Add(sect.Id, value);
        internal void Unregister(int sectId) => data.Remove(sectId);

        /// <summary>基础资料和名册只随显式操作变化。</summary>
        public virtual void OnTick(Sect sect, float deltaTime) { }

        void ISaveTable.Write(string manager, string member, IReadOnlySet<int>? ids)
            => SaveMgr.WriteTable(manager, member, data, ids);

        object ISaveTable.Read(string manager, string member, IReadOnlySet<int>? requiredIds)
            => SaveMgr.ReadTable<T>(manager, member, requiredIds);

        internal IReadOnlyDictionary<int, T> PendingData => SaveMgr.Pending<T>(this);
    }
}
