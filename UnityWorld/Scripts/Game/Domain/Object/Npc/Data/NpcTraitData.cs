using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// NPC 特质数据：存储 NPC 当前持有的 Trait 实例集合
    /// </summary>
    public class NpcTraitData : IDomainDataBase
    {
        // ── 特质表 ────────────────────────────────────

        /// <summary>该 NPC 当前持有的 Trait 实例表（TraitId → Trait）</summary>
        public Dictionary<TraitId, Trait> Traits { get; init; } = new();

        /// <summary>按特质记录授予此角色的卡实例编号。</summary>
        internal Dictionary<TraitId, List<int>> GrantedCards { get; set; } = [];

        /// <summary>亲本传入的特质份数，是否显现由普通持有记录决定。</summary>
        public Dictionary<TraitId, int> InheritedCopies { get; set; } = new();

        /// <summary>出生时实际显现的遗传项，用于亲本传递判定。</summary>
        public HashSet<TraitId> ExpressedInheritance { get; set; } = [];

        /// <summary>隔离持有实例和遗传记录，保留卡实例关联。</summary>
        public IDomainDataBase Clone() => new NpcTraitData
        {
            Traits = Traits.ToDictionary(pair => pair.Key, pair => pair.Value.Clone()),
            GrantedCards = GrantedCards.ToDictionary(pair => pair.Key, pair => new List<int>(pair.Value)),
            InheritedCopies = new(InheritedCopies),
            ExpressedInheritance = new(ExpressedInheritance)
        };

        // ── 日志 ────────────────────────────────────

        /// <summary>保留角色特质日志入口</summary>
        public void Log()
        {
            // TODO: 由 DomainData Log 技能补全
        }
    }
}
