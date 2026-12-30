using UnityWorld.Core;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// 修炼节点定义：功法中每个解锁点的奖励配置
    /// </summary>
    public class CultivationPointDefine
    {
        /// <summary>解锁阈值（修炼点数达到此值时解锁）</summary>
        public int Threshold { get; set; } = 0;

        /// <summary>奖励类型</summary>
        public CultivationPointType Type { get; set; } = CultivationPointType.Card;

        /// <summary>引用 ID（Card/BehaviorCard/Story 的定义 ID）</summary>
        public string RefId { get; set; } = "";

        /// <summary>Modifier 节点领取后记在本册功法上，装备时对修士生效。</summary>
        public StatModifierEntry[] StatModifiers { get; set; } = [];

        /// <summary>抽取奖励要求同时匹配的卡牌标签。</summary>
        public List<string> RequiredTags { get; set; } = [];

        // 启动时从全部卡定义匹配。同一次运行只保存结果，JSON 仅配置 RequiredTags。
        internal string[] MatchingCardIds { get; set; } = [];
    }
}
