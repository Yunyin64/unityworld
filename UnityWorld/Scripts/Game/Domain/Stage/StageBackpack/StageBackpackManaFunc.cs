#nullable enable annotations
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public sealed partial class StageBackpack
    {
        // 背包只保存格上灵元并协调转移；接收资格与已蓄灵状态由卡自身负责。
        /// <summary>默认取源格到卡牌中心的六边格距，可按局内实例替换。</summary>
        public Func<BackpackCell, BackpackCell, int> ManaTargetDistance { get; set; }

        /// <summary>战斗和闭关建盘时读取同一个全局灵尘开关。</summary>
        internal bool ManaDustEnabled { get; set; } = GlobalSettingMgr.Instance!.GetBool("ManaDustEnabled");

        /// <summary>
        /// 只选择可接收灵元的卡，不转移资源。距离与平局规则均独立于格序。
        /// 先补指定色，再比较距离。同距先下方、再左方，最后按实例 Id。
        /// </summary>
        public StageCard? SelectManaTarget(BackpackCell source, ElementType element, IEnumerable<StageCard> cards)
        {
            return cards.Where(c => ReferenceEquals(c.Owner?.Backpack, this) && Placements.ContainsKey(c.Id))
                .Where(c => c.CanAcceptMana(element))
                .Select(c => (Card: c, Center: BackpackCoordinates.ToCell(GetCardPosition(c.Id)!.Value)))
                .OrderByDescending(p => p.Card.NeedsSpecificMana(element))
                .ThenBy(p => ManaTargetDistance(source, p.Center))
                .ThenByDescending(p => p.Center.Y).ThenBy(p => p.Center.X)
                .ThenBy(p => p.Card.Id).Select(p => p.Card).FirstOrDefault();
        }

        /// <summary>选择目标并转移源格灵元；没有可接收卡时留在原格，再次处理已释放的格不会重复分配。</summary>
        public StageCard? AssignManaAt(BackpackCell source, IEnumerable<StageCard> cards)
        {
            if (!Mana.TryGetValue(source, out var element)) return null;
            var selected = SelectManaTarget(source, element, cards);
            return selected != null && TryAssign(source, selected) ? selected : null;
        }

        /// <summary>额外填充不推进扫描。按可用源格等概率抽取，99 表示填充所有可用灵元。</summary>
        internal void AssignMana(ElementType element, int amount)
        {
            var field = Owner.GetField();
            int limit = amount == 99 ? manaByCell.Count : amount;
            for (int i = 0; i < limit; i++)
            {
                // 一枚灵元可能填完最后一个通用缺口，下一次抽取前须重新判断各色的接收资格。
                var sources = manaByCell
                    .Where(p => p.Value.IsBasic && (element.Kind == BaseElementType.None || p.Value.Equals(element)))
                    .Where(p => field.Any(card => card.CanAcceptMana(p.Value)))
                    .Select(p => p.Key).OrderBy(cell => cell.Y).ThenBy(cell => cell.X).ToList();
                if (sources.Count == 0) break;
                AssignManaAt(sources[Owner.Scene.Soul.Random(0, sources.Count)], field);
            }
        }

        /// <summary>生成/测试布置统一入口，不允许覆盖卡或已存在的灵元。</summary>
        public bool PlaceMana(BackpackCell cell, ElementType element)
        {
            if (!CanPlaceMana(cell) || element.Equals(ElementType.None) ||
                (!ManaDustEnabled && element.Equals(ElementType.Dust))) return false;
            manaByCell.Add(cell, element);
            Owner?.Scene?.MarkPresentationEffect();
            return true;
        }

        /// <summary>将源格灵元充入卡牌。开启灵尘时原格留尘，关闭时立即腾空。</summary>
        public bool TryAssign(BackpackCell cell, StageCard card)
        {
            // 同源本场可能复用卡 Id，必须确认接收卡属于当前背包实例。
            if (!ReferenceEquals(card.Owner?.Backpack, this) || !placementsByCard.ContainsKey(card.Id) ||
                !manaByCell.TryGetValue(cell, out var element) || !card.CanAcceptMana(element)) return false;
            var scene = card.Scene;
            var before = scene?.PresentationRecordingEnabled == true
                ? Stage.PresentationCopy(card.AssignedElements.Select(e => e.ToString())) : null;
            if (!card.TryReceiveMana(element)) return false;
            // 充灵回调可能立刻补回原格。灵元飞入卡牌只播一次，腾格时不另播消散。
            bool leaveDust = ManaDustEnabled;
            if (leaveDust) manaByCell[cell] = ElementType.Dust;
            else manaByCell.Remove(cell);
            var owner = card.Owner;
            if (before != null)
                scene.RecordPresentation(StagePresentationKind.ManaAssigned, card.Owner, card,
                    mana: new ManaAssignedPresentation(new PresentationCell(cell.X, cell.Y), element.ToString(), before,
                        Stage.PresentationCopy(card.AssignedElements.Select(e => e.ToString()))));
            card.DispatchManaCharged(element);
            if (leaveDust && scene != null)
            {
                var ctx = new APIContext { Caster = owner, SourceCard = card, Scene = scene };
                ctx.Set("CellX", cell.X);
                ctx.Set("CellY", cell.Y);
                ctx.Set("ChargedElement", element.ToString());
                scene.TriggerEvent("OnManaDustCreated", ctx);
            }
            return true;
        }

        /// <summary>扫回有尘格时先清尘再广播。返回值标记本次访问已经处理过该格资源。</summary>
        internal bool ClearManaDustAt(BackpackCell cell)
        {
            if (!HasManaDust(cell)) return false;
            RemoveManaAt(cell);
            DispatchDustCleared(cell);
            return true;
        }

        // 按格提交实际移除，记录原图标的位置。充能单独播放飞行。
        private void RemoveManaAt(BackpackCell cell)
        {
            if (!manaByCell.Remove(cell, out var element)) return;
            var scene = Owner?.Scene;
            if (scene?.PresentationRecordingEnabled == true)
                scene.RecordPresentation(StagePresentationKind.ManaRemoved, Owner,
                    removed: new PresentationManaCell(new PresentationCell(cell.X, cell.Y), element.ToString(), cardByCell.ContainsKey(cell)));
            scene?.MarkPresentationEffect();
        }

        /// <summary>清除实际占格上的普通灵元和软尘，保留原值供调用方在提交后通知监听者。</summary>
        private IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> RemoveManaFromCells(IReadOnlyList<BackpackCell> cells)
        {
            var removed = cells.Where(manaByCell.ContainsKey)
                .Select(cell => KeyValuePair.Create(cell, manaByCell[cell])).ToArray();
            foreach (var pair in removed) RemoveManaAt(pair.Key);
            return Array.AsReadOnly(removed);
        }

        /// <summary>软尘移除和相关状态提交后，按格通知监听者。</summary>
        internal void DispatchDustCleared(BackpackCell cell)
        {
            var scene = Owner?.Scene;
            if (scene == null) return;
            var ctx = new APIContext { Caster = Owner, Scene = scene };
            ctx.Set("CellX", cell.X);
            ctx.Set("CellY", cell.Y);
            scene.TriggerEvent("OnManaDustCleared", ctx);
        }

        /// <summary>从格上实体稳定排序后不放回抽取并移除，数量不足部分成功，不触碰卡上点亮。</summary>
        public IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> RemoveMana(int amount, ElementType? element, SoulData soul)
            => RemoveMana(amount, element, soul, includeDust: true);

        // 随机减灵包含软尘。回收为 MP 时沿用原有可回收范围。
        internal IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> RemoveMana(int amount, ElementType? element,
            SoulData soul, bool includeDust)
        {
            if (amount <= 0) return Array.Empty<KeyValuePair<BackpackCell, ElementType>>();
            var candidates = manaByCell.Where(p => (includeDust || !p.Value.Equals(ElementType.Dust)) && (!element.HasValue || p.Value.Equals(element.Value)))
                .OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X).ToList();
            var count = Math.Min(amount, candidates.Count);
            var removed = new List<KeyValuePair<BackpackCell, ElementType>>(count);
            for (int i = 0; i < count; i++)
            {
                var index = soul.Random(0, candidates.Count);
                var selected = candidates[index];
                candidates.RemoveAt(index);
                RemoveManaAt(selected.Key);
                removed.Add(selected);
            }
            // 批量移除全部提交后才广播。监听者新补入的灵元不会被这批移除再次选中。
            foreach (var pair in removed)
                if (pair.Value.Equals(ElementType.Dust)) DispatchDustCleared(pair.Key);
            return removed.AsReadOnly();
        }
    }
}
