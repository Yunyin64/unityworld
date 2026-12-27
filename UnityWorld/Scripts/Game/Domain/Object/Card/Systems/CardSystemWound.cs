namespace UnityWorld.Game.Domain
{
    /// <summary>按卡号登记正式伤势。读档时从已经恢复的关键词重建。</summary>
    public sealed class CardSystemWound : CardSystemBase<CardWoundData>
    {
        /// <summary>当前伤势卡的实例记录。</summary>
        protected override Dictionary<int, CardWoundData> _dataTable { get; set; } = new();

        internal void Sync(Card card)
        {
            if (card.IsWound) _dataTable.TryAdd(card.Id, new CardWoundData { CardId = card.Id });
            else Unregister(card.Id);
        }

        /// <summary>由修士真实过周结算，卡牌本身不计时。</summary>
        public override void OnTick(Card card, float deltaTime) { }

        internal void Clear() => _dataTable.Clear();
    }
}
