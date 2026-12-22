namespace UnityWorld.Game.Data
{
    /// <summary>
    /// 功法定义数据管理器
    /// </summary>
    public partial class CultivationDefineMgr : DefineMgrBase<CultivationDefine>
    {
        public static CultivationDefineMgr Instance { get; private set; }

        public CultivationDefineMgr(string path) : base(path)
        {
            Instance = this;
        }

        protected override bool RejectInvalidDefinitions => true;

        // 错误定位到功法和等级，避免只有选中这门功法时才暴露错误。
        protected override void OnLoaded()
        {
            foreach (var method in GetAll())
            {
                method.GetBackpackDefinition(1);
                foreach (var level in method.BackpackLevels.Where(level => level.Level != 1))
                    method.GetBackpackDefinition(level.Level);
            }
        }

        /// <summary>获取指定道途的所有功法</summary>
        public IEnumerable<CultivationDefine> GetByPath(PracticePath path)
            => Query(d => d.PathType == path);

        /// <summary>获取指定道途和境界的功法</summary>
        public IEnumerable<CultivationDefine> GetByPathAndRealm(PracticePath path, int realmLevel)
            => Query(d => d.PathType == path && (d.RealmLevel == 0 || d.RealmLevel == realmLevel));
    }
}
