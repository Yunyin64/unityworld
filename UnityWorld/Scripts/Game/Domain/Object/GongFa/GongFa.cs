using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 修炼槽位：NPC 持有的功法实例
    /// </summary>
    public class GongFa:GameEntityBase, IFormDefine<CultivationDefine>
    {
        /// <summary>实例 ID（= 所属 Card.Id）</summary>
        public int Id { get; set; }

        /// <summary>功法显示名</summary>
        public string DisplayName { get; set; } = "";

        /// <summary>功法定义 ID</summary>
        public string DefineId { get; set; } = "";

        internal GongFaData Data { get; init; } = new();

        /// <summary>当前修炼点数</summary>
        public int CurrentPoint { get => Data.CurrentPoint; set => Data.CurrentPoint = value; }
        /// <summary>
        /// 获取已解锁的修炼节点
        /// </summary>
        public List<CultivationPointDefine> GetUnlockedPoints()
        {
            var define = CultivationDefineMgr.Instance?.Get(DefineId);
            if (define == null) return [];

            return define.Points
                .Where(p => p.Threshold <= CurrentPoint)
                .ToList();
        }

        /// <summary>
        /// 获取下一个待解锁的修炼节点
        /// </summary>
        public CultivationPointDefine GetNextPoint()
        {
            var define = CultivationDefineMgr.Instance?.Get(DefineId);
            if (define == null) return null;

            return define.Points
                .Where(p => p.Threshold > CurrentPoint)
                .OrderBy(p => p.Threshold)
                .FirstOrDefault();
        }

        /// <summary>
        /// 功法是否已修炼完成
        /// </summary>
        public bool IsComplete()
        {
            var define = CultivationDefineMgr.Instance?.Get(DefineId);
            if (define == null) return false;
            return CurrentPoint >= define.MaxPoint;
        }


        /// <summary>格式化功法显示名和定义编号</summary>
        public override string ToString() => $"({DisplayName}:{DefineId})";

        /// <summary>取得本册功法的独立奖励快照。</summary>
        public GongFaRewardData? GetRewards() =>
            ReferenceEquals(GongFaMgr.Instance?.GetById(Id), this) ? GongFaMgr.Instance.Rewards.GetData(Id) : null;

        /// <summary>持有角色确认一个节点的候选卡。</summary>
        public bool TryClaimReward(Npc npc, int node, string cardId) =>
            GongFaMgr.Instance?.Rewards.TryClaim(npc, this, node, cardId) == true;

        /// <summary>领取本册的修炼加成，装备时才对持有者生效。</summary>
        public bool TryClaimModifier(Npc npc, int node) =>
            GongFaMgr.Instance?.Rewards.TryClaimModifier(npc, this, node) == true;

        /// <summary>本册已领的属性，放回卡库后仍可查看。</summary>
        public IReadOnlyList<StatModifierEntry> GetStatModifiers() =>
            ReferenceEquals(GongFaMgr.Instance?.GetById(Id), this) ? GongFaMgr.Instance.Stats.GetData(Id)!.GetModifiers() : [];

        /// <summary>记录功法实例、进度和各奖励节点。</summary>
        public override void LogAllInfo()
        {
            LogMgr.Instance.Dbg("{0} 修炼点 {1}", this, CurrentPoint);
            GetRewards()?.Log();
            if (ReferenceEquals(GongFaMgr.Instance?.GetById(Id), this)) GongFaMgr.Instance.Stats.GetData(Id)!.Log();
        }
    }

}
