using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    public partial class StageCard
    {
        private CardKeywordData stageKeywords = new();

        /// <summary>入场脚本和战斗派生的关键词仅写入本场副本。</summary>
        public override CardKeywordData KeywordData => stageKeywords;

        /// <summary>本场开始时的功法进度；候补再入场沿用同一册快照。</summary>
        public int? GongFaPoints { get; private set; }

        /// <summary>只供详情与回放显示。修炼加成由角色属性带入本场，召回和再部署都不改变它。</summary>
        public IReadOnlyList<StatModifierEntry> GongFaStatModifiers { get; private set; } = [];

        // ── 装备与卡组 ──

        /// <summary>读取本场装备快照与当前有效的属性修正。</summary>
        public override Equip GetEquip() => Owner?.ReadStageEquipment(Id);

        /// <summary>按编号查局内可用的装备父卡</summary>
        protected override Card FindEquipmentCard(int id) => Owner?.FindStageCard(id);

        /// <summary>读取带局内临时修正的绑定装备</summary>
        protected override Equip ReadBoundEquipment(Card equipmentCard) => Owner?.ReadStageEquipment(equipmentCard.Id);

        /// <summary>本卡在持有者场上卡牌列表中的位置。</summary>
        public int GetDeckIndex() => Owner?.GetField().IndexOf(this) ?? -1;

        // ── 阶段 ──

        /// <summary>普通攻防从发动到出槽或取消都占用来源卡，包括尚未轮到的后招。</summary>
        public bool IsPending => Phase == StageCardPhase.InPending;

        // 法术与招式每次发动只结算一次。法宝发动与常驻被动的开场结算各走自己的时序。
        /// <summary>已提交的用卡是否仍待生效</summary>
        private bool AwaitingApply => CallMainKeyword("PaidUseAwaitsApply") is true;

        // 同时供属性光环、结算修正和冻结免疫判定。候补卡也有脚本，必须同时检查场地。
        internal bool HasFieldEffect => Owner?.IsActive == true && Owner.GetField().Contains(this)
            && CallMainKeyword("CanRespond", argument: true) is true;

        // ── 定身与冻结 ──

        /// <summary>本卡是否处于定身，定身期间无法滑移。</summary>
        internal bool IsRooted { get; private set; }

        /// <summary>本卡在本场本场中是否免疫新施加的定身。</summary>
        private bool IsRootImmune { get; set; }

        /// <summary>使在场卡牌定身，持续到解除或召回。</summary>
        internal void Root()
        {
            if (IsRooted || IsRootImmune || !HasFieldPlacement) return;
            IsRooted = true;
            Scene?.MarkPresentationEffect();
        }

        /// <summary>解除本卡的定身。</summary>
        internal void ClearRoot()
        {
            if (!IsRooted) return;
            IsRooted = false;
            Scene?.MarkPresentationEffect();
        }

        /// <summary>给场上卡牌授予定身免疫，已施加的定身由解除动作处理。</summary>
        internal void GrantRootImmunity()
        {
            if (IsRootImmune || !HasFieldPlacement) return;
            IsRootImmune = true;
            Scene?.MarkPresentationEffect();
        }

        /// <summary>本卡是否会在下次完整扫描时跳过发动并解冻。</summary>
        public bool IsFrozen { get; private set; }
        /// <summary>按方向和关键词生效的抗冻结光环</summary>
        private readonly HashSet<(string Direction, string Keyword)> freezeImmunityAuras = new();

        /// <summary>注册覆盖指定方位和关键词的抗冻结光环</summary>
        internal void GrantFreezeImmunityAura(string direction, string keyword)
        {
            if (direction is not ("All" or "Adjacent") && !StageBackpack.FixedDirections.Contains(StageBackpack.ReadSlideDirection(direction))) return;
            if (freezeImmunityAuras.Add((direction, keyword))) Scene?.MarkPresentationEffect();
        }

        // 冻结时按当前布局查覆盖，来源失活和滑移会即时反映在判定中。
        /// <summary>检查本卡是否处在可响应的抗冻结光环内</summary>
        internal bool IsFreezeImmune()
        {
            if (Owner == null || !Owner.Backpack.Placements.TryGetValue(Id, out var cells)) return false;
            foreach (var source in Owner.GetField())
            {
                if (source.freezeImmunityAuras.Count == 0 || !source.HasFieldEffect) continue;
                var sourceCells = Owner.Backpack.GetCardCells(source.Id);
                foreach (var (direction, keyword) in source.freezeImmunityAuras)
                {
                    if (keyword != "Any" && !HasKeyword(keyword)) continue;
                    if (direction == "All" || (source != this && Owner.Backpack.HasSharedEdge(sourceCells, cells, direction)))
                        return true;
                }
            }
            return false;
        }

        /// <summary>尝试冻结卡牌一次，先检查当前光环覆盖。</summary>
        public bool Freeze()
        {
            if (IsFrozen || IsFreezeImmune()) return false;
            IsFrozen = true;
            Scene?.RecordCardEffect(this, nameof(IsFrozen), false, true);
            Log("冻结：下次完整扫描跳过后解除");
            return true;
        }
        /// <summary>解除冻结后只接受新事件，不重放冻结时已经入队的充满或破盾等通知。</summary>
        internal bool Thaw()
        {
            if (!IsFrozen) return false;
            IsFrozen = false;
            Scene?.RecordCardEffect(this, nameof(IsFrozen), true, false);
            if (HasEventOpportunity) readyAfterEvent = Scene.LastEventId;
            return true;
        }

        /// <summary>在完整扫描末格解冻，并报告是否因此跳过发动</summary>
        internal bool ConsumeFreezeAtScanEnd()
        {
            if (!Thaw()) return false;
            Log("完整扫描：跳过主动机会并解冻");
            return true;
        }

    }
}
