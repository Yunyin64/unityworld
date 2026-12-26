namespace UnityWorld.Game.Data
{
    /// <summary>按定义 ID 加载培养的起始条件。</summary>
    public sealed class TrainDefineMgr : DefineMgrBase<TrainDefine>
    {
        /// <summary>当前数据集的培养定义。</summary>
        public static TrainDefineMgr Instance { get; private set; }

        protected override bool RejectInvalidDefinitions => true;

        /// <summary>读取培养定义表。</summary>
        public TrainDefineMgr(string path) : base(path) => Instance = this;
    }
}
