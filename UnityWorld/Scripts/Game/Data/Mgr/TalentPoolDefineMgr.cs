namespace UnityWorld.Game.Data
{
    /// <summary>加载各时代可复用的人才小池，并检查每份配置。</summary>
    public sealed class TalentPoolDefineMgr : DefineMgrBase<TalentPoolDefine>
    {
        /// <summary>当前世界的人才小池定义目录。</summary>
        public static TalentPoolDefineMgr Instance { get; private set; }

        /// <summary>注册指定目录下的人才小池定义管理器。</summary>
        public TalentPoolDefineMgr(string path) : base(path) => Instance = this;

        protected override bool RejectInvalidDefinitions => true;

        protected override void OnLoaded()
        {
            foreach (var pool in GetAll()) pool.Validate();
        }
    }
}
