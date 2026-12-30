using System.Text.Json;

namespace UnityWorld.Game.Data
{
    /// <summary>加载组织定义，按定义编号查询初始资料。</summary>
    public sealed class SectDefineMgr : DefineMgrBase<SectDefine>
    {
        /// <summary>本次数据加载使用的组织定义表。</summary>
        public static SectDefineMgr Instance { get; private set; }

        protected override bool RejectInvalidDefinitions => true;

        /// <summary>指定组织定义文件。</summary>
        public SectDefineMgr(string path) : base(path) => Instance = this;

        internal SectDefine Require(string id) => GetRequired(id);

        internal IndependentNpcEntry[] IndependentNpcs { get; private set; } = [];

        // 人物、组织和境界都加载完成后，统一核对跨表引用。
        internal void LoadPopulation(MapCatalog map, JsonElement settings)
        {
            var rows = settings.EnumerateArray().Single(row => row.GetProperty("Key").GetString() == "IndependentNpcs");
            IndependentNpcs = rows.GetProperty("ListValue").Deserialize<IndependentNpcEntry[]>(MapCatalog.JsonOptions)!;
            foreach (var npc in NpcDefineMgr.Instance.GetAll())
                map.ValidatePlacement($"Npc/{npc.ID}", npc.InitialPlacement, Error);
            foreach (var region in map.Regions.Values)
            {
                if (region.SectLayout != null)
                    foreach (var id in region.SectLayout.Values)
                        if (!Contains(id)) Error(region.ID, $"SectLayout 引用未知组织 {id}");
                if (region.NpcLayout != null)
                    foreach (var id in region.NpcLayout.Values)
                        if (!NpcDefineMgr.Instance.Contains(id)) Error(region.ID, $"NpcLayout 引用未知人物 {id}");
            }
            foreach (var sect in GetAll())
            {
                map.ValidatePlacement($"Sect/{sect.ID}", sect.InitialPlacement, Error);
                foreach (var entry in sect.FixedMembers)
                {
                    if (!NpcDefineMgr.Instance.Contains(entry.NpcDefineId))
                        Error(sect.ID, $"FixedMembers 引用未知人物 {entry.NpcDefineId}");
                    if (entry.Count < 1 || entry.Radius < 0) Error(sect.ID, "FixedMembers 人数或半径无效");
                }
                foreach (var entry in sect.RandomMembers)
                {
                    ValidatePerson(sect.ID + ".RandomMembers", entry);
                    if (entry.MinCount < 0 || entry.MaxCount < entry.MinCount || entry.Radius < 0)
                        Error(sect.ID, "RandomMembers 人数范围或半径无效");
                }
            }
            for (int i = 0; i < IndependentNpcs.Length; i++)
            {
                string path = $"IndependentNpcs[{i}]";
                ValidatePerson(path, IndependentNpcs[i]);
                map.ValidatePlacement(path, IndependentNpcs[i].InitialPlacement, Error);
            }

            static void ValidatePerson(string path, RandomNpcEntry person)
            {
                if (!Enum.IsDefined(person.NpcType)) Error(path, $"未知种族 {person.NpcType}");
                if (!RealmDefineMgr.Instance.Contains(person.RealmId)) Error(path, $"未知境界 {person.RealmId}");
                if (!float.IsFinite(person.InitAge) || person.InitAge < 0) Error(path, "初始年龄无效");
            }

            static void Error(string path, string reason) => throw new InvalidDataException($"{path}: {reason}");
        }
    }
}
