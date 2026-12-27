using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>行为卡是世界卡牌的附属实例，和所属 Card 共用实例编号。</summary>
    public sealed class BehaviorCard : GameEntityBase, IFormDefine<BehaviorCardDefine>
    {
        /// <summary>对应的世界卡实例 ID。</summary>
        public int Id { get; }

        /// <summary>行为与普通卡共用的定义 ID。</summary>
        public string DefineId { get; set; }

        /// <summary>行为名称。</summary>
        public string DisplayName { get; set; }

        private int? ownerId;
        internal BehaviorCardData Data { get; init; } = new();

        /// <summary>卡牌入库时绑定的持有者，实际持有关系以 NPC 的持卡数据为准。</summary>
        public int OwnerId => ownerId.Value;

        /// <summary>本张卡成功开始行为的次数。查看与整备不计次。</summary>
        public int UsageCount { get => Data.UsageCount; internal set => Data.UsageCount = value; }

        internal BehaviorCard(int cardId, BehaviorCardDefine define)
        {
            Id = cardId;
            DefineId = define.ID;
            DisplayName = define.DisplayName;
        }

        internal void Attach(int npcId)
        {
            if (ownerId.HasValue && ownerId != npcId)
                throw new InvalidOperationException($"行为卡 {Id} 已由角色 {ownerId} 持有。");
            ownerId = npcId;
        }

        /// <summary>记录行为卡来源、持有者与使用次数。</summary>
        public override void LogAllInfo() =>
            LogMgr.Instance.Dbg("[BehaviorCard] {0} Owner={1} UsageCount={2}", this, ownerId, UsageCount);

        /// <summary>输出行为卡实例和定义信息。</summary>
        public override string ToString() => $"BehaviorCard({Id}, {DefineId}, {DisplayName})";
    }
}
