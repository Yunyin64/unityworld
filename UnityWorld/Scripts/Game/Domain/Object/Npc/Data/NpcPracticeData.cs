using System.Collections.Generic;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>NPC 的境界进度与修炼选择。</summary>
    public class NpcPracticeData : IDomainDataBase
    {

        /// <summary>修士当前所处的境界。只保存定义 ID，复制进度时一并保留。</summary>
        public string CurrentRealmId { get; internal set; } = "";

        /// <summary>名称与修为上限共用同一份境界定义，空丹田也可读取。</summary>
        public RealmDefine? CurrentRealm => string.IsNullOrEmpty(CurrentRealmId)
            ? null : RealmDefineMgr.Instance.Get(CurrentRealmId);

        /// <summary>当前境界等级。未入境为零。</summary>
        public int CurrentRealmLevel => CurrentRealm?.Level ?? 0;

        /// <summary>单独选书的记录。当前日常和闭关只读取正式构筑的主功法。</summary>
        public List<int> NowGongFaCardIds { get; private set; } = [];

        /// <summary>境界进度值（用于突破判定）</summary>
        public int RealmProgress { get; set; } = 0;

        /// <summary>是否正在闭关修炼</summary>
        public bool IsInCultivation { get; set; } = false;

        // ── 便捷查询 ────────────────────────────────────────

        /// <summary>读取单独选择的功法，不代表当前正式主功法。</summary>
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
            LogMgr.Instance.Dbg("│  当前境界:      {0}    境界进度: {1}/{2}", CurrentRealmId, RealmProgress, CurrentRealm?.ProgressRequired ?? 0);
            LogMgr.Instance.Dbg("│  独立选书记录:  {0}", GetNowGongFa()?.ToString() ?? "无");
            LogMgr.Instance.Dbg("│  是否闭关:      {0}", IsInCultivation.ToString());
            LogMgr.Instance.Dbg("└───────────────────────────────────────────");
        }
    }

    public partial class Npc
    {
        /// <summary>读取已保存的主功法实例。空丹田时日常不练功，闭关仍可进入准备页。</summary>
        public GongFa? GetMainGongFa() =>
            NpcMgr.Instance.CardSystem.GetWorldData(this).MainGongFaCardId is int id
                ? GongFaMgr.Instance.GetById(id) : null;

        /// <summary>取得独立选书接口保存的记录。</summary>
        public GongFa GetNowGongFaData() => PracticeData.GetNowGongFa();
    }
}
