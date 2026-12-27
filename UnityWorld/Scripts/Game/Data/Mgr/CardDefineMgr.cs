namespace UnityWorld.Game.Data
{
    /// <summary>
    /// Card 模板定义数据管理器
    /// </summary>
    public class CardDefineMgr : DefineMgrBase<CardDefine>
    {
        public static CardDefineMgr Instance { get; private set; }

        public CardDefineMgr(string path) : base(path)
        {
            Instance = this;
        }

        internal void ValidateWound(string id, int size)
        {
            var card = GetRequired(id);
            if (!card.Keywords.Contains("Wound") || !card.Keywords.Contains("Resident") ||
                card.Keywords.Contains("Temp") || card.GetShape().Count != size)
                throw new InvalidDataException($"伤势卡 {id} 应为 {size} 格常驻伤势。");
        }
    }
}
