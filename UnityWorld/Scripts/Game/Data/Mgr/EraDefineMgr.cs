namespace UnityWorld.Game.Data
{
    /// <summary>从时代目录加载定义，按稳定 ID 索引。</summary>
    public sealed class EraDefineMgr : DefineMgrBase<EraDefine>
    {
        /// <summary>当前世界的时代定义目录。</summary>
        public static EraDefineMgr Instance { get; private set; }

        /// <summary>注册指定目录下的时代定义管理器。</summary>
        public EraDefineMgr(string path) : base(path) => Instance = this;

        protected override bool RejectInvalidDefinitions => true;
    }
}
