using System.Collections.Generic;
using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>NPC 的境界进度与修炼选择。</summary>
    public class NpcPracticeData : IDomainDataBase
    {

        /// <summary>当前境界等级</summary>
        public int CurrentRealmLevel { get; set; } = 0;

        /// <summary>当前修炼功法的卡实例 ID 列表。</summary>
        public List<int> NowGongFaCardIds { get; private set; } = [];

        /// <summary>境界进度值（用于突破判定）</summary>
        public int RealmProgress { get; set; } = 0;

        /// <summary>是否正在闭关修炼</summary>
        public bool IsInCultivation { get; set; } = false;

        // ── 便捷查询 ────────────────────────────────────────

        /// <summary>获取当前修炼的 GongFa 实例</summary>
        public GongFa GetNowGongFa() => NowGongFaCardIds.Count == 0
            ? null : GongFaMgr.Instance?.GetById(NowGongFaCardIds[0]);

        // ── IDomainDataBase ─────────────────────────────────

        /// <summary>复制修炼进度及独立的功法选择列表。</summary>
        public NpcPracticeData Clone()
        {
            var copy = (NpcPracticeData)MemberwiseClone();
            copy.NowGongFaCardIds = [.. NowGongFaCardIds];
            return copy;
        }
        /// <summary>通过领域数据接口复制修炼进度</summary>
        IDomainDataBase IDomainDataBase.Clone() => Clone();


        /// <summary>记录角色境界、修炼进度、功法和闭关状态</summary>
        public void Log()
        {
            LogMgr.Instance.Dbg("┌── PracticeData · 修炼进度 ──────────────────────────");
            LogMgr.Instance.Dbg("│  当前境界:      {0}    境界进度: {1}", CurrentRealmLevel, RealmProgress);
            LogMgr.Instance.Dbg("│  当前修炼功法:  {0}", GetNowGongFa()?.ToString() ?? "无");
            LogMgr.Instance.Dbg("│  是否闭关:      {0}", IsInCultivation.ToString());
            LogMgr.Instance.Dbg("└───────────────────────────────────────────");
        }
    }

    public partial class Npc
    {
        /// <summary>获取当前修炼的 GongFa 实例</summary>
        public GongFa GetNowGongFaData() => PracticeData.GetNowGongFa();
    }
}
