using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain.Combat
{
    public sealed partial class CombatBackpack
    {
        /// <summary>允许尝试的四个滑动方向</summary>
        private static readonly CombatCardSlideType[] SlideDirections =
            [CombatCardSlideType.Up, CombatCardSlideType.Down, CombatCardSlideType.Left, CombatCardSlideType.Right];

        // Lua 可以直接传枚举；已有模板和空间条件传方向名。数字和未知名称都没有方向。
        /// <summary>从枚举或名称解析滑动方向</summary>
        internal static CombatCardSlideType ReadSlideDirection(object value) => value switch
        {
            CombatCardSlideType direction => direction,
            string name when Enum.IsDefined(typeof(CombatCardSlideType), name) => Enum.Parse<CombatCardSlideType>(name),
            _ => CombatCardSlideType.None
        };

        /// <summary>把滑动方向转换为一格的坐标差</summary>
        private static BackpackCell DirectionOffset(CombatCardSlideType direction) => direction switch
        {
            CombatCardSlideType.Up => new(0, -1),
            CombatCardSlideType.Down => new(0, 1),
            CombatCardSlideType.Left => new(-1, 0),
            CombatCardSlideType.Right => new(1, 0),
            _ => default
        };

        /// <summary>检查两组占格是否按指定方位共享边</summary>
        internal static bool HasSharedEdge(IReadOnlyList<BackpackCell> reference,
            IReadOnlyList<BackpackCell> candidate, string direction)
        {
            if (direction == "Neighbor")
                return reference.Any(a => candidate.Any(b => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) == 1));

            var offset = DirectionOffset(ReadSlideDirection(direction));
            return offset != default && reference.Any(cell => candidate.Contains(new(cell.X + offset.X, cell.Y + offset.Y)));
        }

        /// <summary>尝试沿选定方向滑动卡牌并更新占格</summary>
        internal bool TrySlide(CombatCard card, CombatCardSlideType direction, CombatNpc mover, CombatCard sourceCard)
        {
            if (!ReferenceEquals(card?.Owner?.Backpack, this)) return false;
            var id = card.Id;
            if (card.IsFixed || card.IsMainCard() || card.IsVitalCard() || card.IsRooted ||
                card.CheckPhase(CombatCardPhase.InPending) || ReferenceEquals(card.Owner.PendingSlot?.SourceCard, card) ||
                !_placements.TryGetValue(id, out var oldCells)) return false;

            if (direction == CombatCardSlideType.Random)
            {
                // 每个能迈出第一步的方向只算一次，能滑几格不影响抽中概率。
                var available = SlideDirections.Where(candidate => CanPlace(oldCells, allowMana: true,
                    offset: DirectionOffset(candidate), ignoredCardId: id)).ToArray();
                if (available.Length == 0) return false;
                direction = available.Length == 1 ? available[0] : available[card.Scene.Soul.Random(0, available.Length)];
            }

            var offset = DirectionOffset(direction);
            if (offset == default) return false;
            int distance = 0;
            while (CanPlace(oldCells, allowMana: true,
                offset: new(offset.X * (distance + 1), offset.Y * (distance + 1)), ignoredCardId: id))
                distance++;
            if (distance == 0) return false;

            // 确定终点后才改布局，沿途灵元保留。事件中的 direction 此时已是实际方向。
            var destination = oldCells.Select(cell => new BackpackCell(cell.X + offset.X * distance, cell.Y + offset.Y * distance)).ToArray();
            var placement = _layout.PlacedCards.Single(entry => entry.CardId == id);
            var from = placement.Position ?? throw new InvalidOperationException($"场上卡 {id} 缺少锚点。");
            var to = new BackpackPosition(from.X + offset.X * distance, from.Y + offset.Y * distance);
            foreach (var cell in oldCells) _cardCells.Remove(cell);
            foreach (var cell in destination)
            {
                if (!HasManaDust(cell)) RemoveManaAt(cell);
                _cardCells.Add(cell, id);
            }

            _placements[id] = Array.AsReadOnly(destination);
            placement.Position = to;
            placement.OccupiedCells = [.. destination];
            if (destination.Any(cell => cell.Y < Row || (cell.Y == Row && cell.X <= ScannedColumn)))
                _movedPastScan[id] = Round;
            else
                _movedPastScan.Remove(id);
            Owner?.Scene?.MarkPresentationEffect();

            // 占格和扫描状态已提交。从被位移一侧报告结果。
            var moved = new APIContext { Caster = card.Owner, SourceCard = card, Scene = card.Scene };
            // 监听可能晚于下一次位移。快照保留提交时的参照卡和目标卡完整占格。
            moved.EventPlacements = _placements.ToDictionary(pair => pair.Key, pair => pair.Value);
            moved.Set("MovedCard", card);
            // 位移事件对 Lua 沿用方向名，脚本仍可直接和 "Right" 等字符串比较。
            moved.Set("Direction", direction.ToString());
            moved.Set("OldX", from.X);
            moved.Set("OldY", from.Y);
            moved.Set("NewX", to.X);
            moved.Set("NewY", to.Y);
            var scene = moved.Scene;
            scene.TriggerCombatEvent("OnCardDisplaced", moved);
            if (mover != null && !ReferenceEquals(mover, moved.Caster))
            {
                // 同一次位移的坐标和目标相同，发起方事件使用发起者的身份。
                var displacedOther = moved.CopyForEvent();
                displacedOther.Caster = mover;
                displacedOther.SourceCard = sourceCard;
                scene.TriggerCombatEvent("OnDisplaceOtherCard", displacedOther);
            }
            return true;
        }

        // 卡牌完整形状的选位、插入和移除。
        /// <summary>寻找保持完整形状的位置。优先纯空位，再按行序尝试灵元让位。</summary>
        public IReadOnlyList<BackpackCell> FindPlacement(Card card, bool replaceMana)
        {
            var shape = card.BaseData.Shape;
            foreach (var allowMana in replaceMana ? new[] { false, true } : new[] { false })
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (CanPlace(shape, allowMana, new(x, y)))
                    return Array.AsReadOnly(shape.Select(cell => new BackpackCell(x + cell.X, y + cell.Y)).ToArray());
            }
            return null;
        }

        /// <summary>原子地插入整张卡，返回实际被替代的灵元位置；不拆格或移动其他卡。</summary>
        public IReadOnlyList<BackpackCell> Insert(Card card, bool replaceMana)
        {
            NpcSystemCard.ValidateCard(card);
            if (_placements.ContainsKey(card.Id)) throw new InvalidOperationException("卡牌已在背包中。");
            var cells = FindPlacement(card, replaceMana) ?? throw new InvalidOperationException($"无法容纳完整卡牌形状：{card.DefineId}。布局违反完整放置的设计约束，请修正数据。");
            var position = BackpackCoordinates.ToPosition(new(cells.Min(c => c.X), cells.Min(c => c.Y)));
            var replaced = InsertAt(card, position, cells);
            return Array.AsReadOnly(replaced.Select(pair => pair.Key).ToArray());
        }

        /// <summary>查询指定形状能放进有效格且不压其他卡的锚点。左右方向按与参照的距离排序。</summary>
        internal IReadOnlyList<BackpackPosition> FindPlacementAnchors(List<BackpackCell> shape, CombatCardSlideType direction,
            IReadOnlyList<BackpackCell> reference)
        {
            bool directional = direction is CombatCardSlideType.Left or CombatCardSlideType.Right;
            if (directional ? reference is not { Count: > 0 } : direction != CombatCardSlideType.Random) return [];
            if (!ShapeDefine.HasValidBody(shape)) return [];

            int right = shape.Max(cell => cell.X);
            int bottom = shape.Max(cell => cell.Y);
            int edge = direction switch
            {
                CombatCardSlideType.Left => reference.Min(cell => cell.X),
                CombatCardSlideType.Right => reference.Max(cell => cell.X),
                _ => 0
            };
            var rows = directional ? reference.Select(cell => cell.Y).ToHashSet() : null;
            var positions = new List<BackpackPosition>();
            for (int y = 0; y < Height - bottom; y++)
            {
                if (rows != null && !shape.Any(cell => rows.Contains(y + cell.Y))) continue;
                for (int x = 0; x < Width - right; x++)
                {
                    if (direction == CombatCardSlideType.Left && x + right >= edge ||
                        direction == CombatCardSlideType.Right && x <= edge) continue;
                    if (CanPlace(shape, allowMana: true, offset: new(x, y)))
                        positions.Add(new(x + 1, y + 1));
                }
            }
            return direction switch
            {
                CombatCardSlideType.Left => positions.OrderByDescending(at => at.X).ThenBy(at => at.Y).ToArray(),
                CombatCardSlideType.Right => positions.OrderBy(at => at.X).ThenBy(at => at.Y).ToArray(),
                _ => positions
            };
        }

        /// <summary>重新检查候补和整张卡的占格，确认后提交位置并清除落点上的资源。</summary>
        internal bool TryInsertDeployed(CombatCard card, BackpackPosition position,
            out IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> replaced)
        {
            replaced = [];
            if (!_cardData.Reserve.Contains(card.Id) || _placements.ContainsKey(card.Id) ||
                position.X < 1 || position.Y < 1 || position.X > Width || position.Y > Height) return false;
            var shape = card.BaseData.Shape;
            if (!ShapeDefine.HasValidBody(shape) ||
                shape.Any(cell => cell.X > Width - position.X || cell.Y > Height - position.Y)) return false;
            var cells = NpcSystemBackpack.CellsFromPosition(card, position);
            if (!CanPlace(cells, allowMana: true)) return false;

            replaced = InsertAt(card, position, cells);
            // 牌有任何一格越过扫描线时，本轮不会补扫或结算其末格。
            if (cells.Any(cell => cell.Y < Row || cell.Y == Row && cell.X <= ScannedColumn))
                _movedPastScan[card.Id] = Round;
            return true;
        }

        /// <summary>逐格检查平移后的占格。移动已有卡时允许落回该卡的旧占格。</summary>
        private bool CanPlace(IReadOnlyList<BackpackCell> cells, bool allowMana,
            BackpackCell offset = default, int? ignoredCardId = null)
        {
            foreach (var cell in cells)
            {
                var target = new BackpackCell(cell.X + offset.X, cell.Y + offset.Y);
                if (!_validCells.Contains(target) ||
                    (_cardCells.TryGetValue(target, out int occupant) && occupant != ignoredCardId) ||
                    (!allowMana && _mana.ContainsKey(target)))
                    return false;
            }
            return true;
        }

        private IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> InsertAt(Card card, BackpackPosition position,
            IReadOnlyList<BackpackCell> cells)
        {
            NpcSystemBackpack.SetPosition(_layout, card, position, BackpackRotation.None);
            var replaced = RemoveManaFromCells(cells);
            foreach (var cell in cells) _cardCells.Add(cell, card.Id);
            _placements.Add(card.Id, Array.AsReadOnly(cells.OrderBy(c => c.Y).ThenBy(c => c.X).ToArray()));
            // 运行时摆放和卡组都只写入战斗副本。
            _cardData.Reserve.Remove(card.Id);
            if (!_cardData.Field.Contains(card.Id)) _cardData.Field.Add(card.Id);
            if (!_cardData.AllCardIds.Contains(card.Id))
            {
                _cardData.AllCardIds.Add(card.Id);
                _cardData.AllCards.Add(card);
            }
            return replaced;
        }

        /// <summary>移除场上卡的摆放和出战记录。召回时同时清理原占格上的资源。</summary>
        internal IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> RemoveCard(int cardId, bool clearMana = false)
        {
            if (IsMainCard(cardId) || IsVitalCard(cardId))
                throw new InvalidOperationException("主功法或本命物固定卡不能移除。");
            if (!_placements.Remove(cardId, out var cells)) return [];
            IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> removed = clearMana ? RemoveManaFromCells(cells) : [];
            _movedPastScan.Remove(cardId);
            foreach (var cell in cells) _cardCells.Remove(cell);
            _layout.PlacedCards.RemoveAll(entry => entry.CardId == cardId);
            _cardData.Field.Remove(cardId);
            return removed;
        }
    }
}
