using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// Card 运行时实例（轻量句柄）
    /// 持有身份信息，按卡号访问各系统的数据。
    /// </summary>
    public partial class Card : GameEntityBase, IFormDefine<CardDefine>
    {
        /// <summary>卡牌实例编号</summary>
        public int Id {get;set;}
        /// <summary>来源的 CardDefine ID</summary>
        public string DefineId { get; set; } = "";

        /// <summary>卡牌显示名称（用于日志/UI，优先使用此字段）</summary>
        public string DisplayName { get; set; } = "";

        /// <summary>是否带有「行为」附加关键词。</summary>
        public bool IsBehavior => HasKeyword("Behavior");

        /// <summary>是否已按本张卡的实例 ID 绑定行为。</summary>
        public bool IsBehaviorCard => GetBehaviorCard() != null;

        /// <summary>读取行为附属实例。普通卡没有对应数据。</summary>
        public BehaviorCard? GetBehaviorCard() => BehaviorCardMgr.Instance?.GetById(Id);
        // ── 日志 ──────────────────────────────────────────────


        /// <summary>层次化日志输出</summary>
        public override void LogAllInfo()
        {
            LogMgr.Instance.Dbg("┌══ Card · {0} ══════════════════════════════", DisplayName);
            LogMgr.Instance.Dbg("│  DefineId: {0}", DefineId);
            BaseData.Log();
            KeywordData.Log();
            WoundData?.Log();
            LogMgr.Instance.Dbg("└═══════════════════════════════════════════");
        }


        /// <summary>格式化卡牌定义编号和显示名</summary>
        public override string ToString()
        {
            return $"Card({DefineId}, {DisplayName})";
        }
    }
}
