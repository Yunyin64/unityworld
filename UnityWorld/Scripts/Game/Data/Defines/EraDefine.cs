namespace UnityWorld.Game.Data
{
    /// <summary>世界时代。稳定 ID 供其他玩法引用，轮替位置由 Order 单独决定。</summary>
    public sealed class EraDefine : DefineBase
    {
        /// <summary>按正整数从小到大轮替，各时代不能重号。</summary>
        public int Order { get; set; }

        /// <summary>时代的背景与特点。</summary>
        public string Description { get; set; } = "";

        /// <summary>本时代使用的人才小池定义 ID。</summary>
        public string PoolId { get; set; } = "";

        /// <summary>按特质定义 ID 指定额外投放的份数，不消耗天道库存。</summary>
        public Dictionary<string, int> BonusTraits { get; set; } = [];
    }
}
