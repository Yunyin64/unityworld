using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public sealed partial class StageBackpack
    {
        // 与 BackpackCoordinates.Neighbor 的顺时针编号一致。上、下只用于显式滑移。
        internal static readonly StageCardSlideType[] FixedDirections =
        [
            StageCardSlideType.Right, StageCardSlideType.DownRight, StageCardSlideType.DownLeft,
            StageCardSlideType.Left, StageCardSlideType.UpLeft, StageCardSlideType.UpRight
        ];

        // Lua 可以直接传枚举；已有模板和空间条件传方向名。数字和未知名称都没有方向。
        /// <summary>从枚举或名称解析滑动方向</summary>
        internal static StageCardSlideType ReadSlideDirection(object value) => value switch
        {
            StageCardSlideType direction => direction,
            string name when Enum.IsDefined(typeof(StageCardSlideType), name) => Enum.Parse<StageCardSlideType>(name),
            _ => StageCardSlideType.None
        };

        /// <summary>按原主包的行奇偶判断两张牌的真实共边，触及多条边也只命中一次。</summary>
        internal bool HasSharedEdge(IReadOnlyList<BackpackCell> reference,
            IReadOnlyList<BackpackCell> candidate, string direction)
        {
            if (direction == "Adjacent")
                return reference.Any(a => candidate.Any(b => BackpackCoordinates.Distance(a, b, localLayout.MainOrigin) == 1));

            int side = Array.IndexOf(FixedDirections, ReadSlideDirection(direction));
            return side >= 0 && reference.Any(c => candidate.Contains(BackpackCoordinates.Neighbor(c, side, localLayout.MainOrigin)));
        }

        /// <summary>尝试沿选定方向滑动卡牌并更新占格</summary>
        internal bool TrySlide(StageCard card, StageCardSlideType direction, StageNpc mover, StageCard sourceCard)
        {
            if (!ReferenceEquals(card?.Owner?.Backpack, this)) return false;
            var id = card.Id;
            if (card.IsFixed || card.IsMainCard() || card.IsVitalCard() || card.IsRooted ||
                card.CheckPhase(StageCardPhase.InPending) || card.Scene?.IsPending(card) == true ||
                !placementsByCard.TryGetValue(id, out var oldCells)) return false;

            var origin = localLayout.MainOrigin;
            var body = oldCells.Select(c => BackpackCoordinates.ToAxial(c, origin)).ToArray();
            // 同一轴差平移整张牌。每次都从出发占格算，避免跨行时把卡形拉歪。
            BackpackCell[] Project(int dq, int dr)
            {
                var cells = body.Select(c => BackpackCoordinates.FromAxial((c.Q + dq, c.R + dr), origin)).ToArray();
                return CanPlace(cells, allowMana: true, ignoredCardId: id) ? cells : null;
            }

            BackpackCell[] Step(StageCardSlideType move, int distance)
            {
                if (move is StageCardSlideType.Up or StageCardSlideType.Down)
                {
                    int dr = move == StageCardSlideType.Up ? -distance : distance;
                    int left = -dr >> 1;
                    // 偶数层只有中线，奇数层先试左半格，整牌放不下才试右半格。
                    return Project(left, dr) ?? ((distance & 1) == 1 ? Project(left + 1, dr) : null);
                }

                int side = Array.IndexOf(FixedDirections, move);
                if (side < 0) return null;
                var (q, r) = BackpackCoordinates.ToAxial(BackpackCoordinates.Neighbor(default, side));
                return Project(q * distance, r * distance);
            }

            if (direction == StageCardSlideType.Random)
            {
                // 每条能走第一步的射线一票，和滑动距离无关。
                var available = FixedDirections.Where(candidate => Step(candidate, 1) != null).ToArray();
                if (available.Length == 0) return false;
                direction = available.Length == 1 ? available[0] : available[card.Scene.Soul.Random(0, available.Length)];
            }

            var destination = Step(direction, 1);
            if (destination == null) return false;
            for (int distance = 2; Step(direction, distance) is { } next; distance++)
                destination = next;

            // 只提交终点。跨行后外接框的左上角可能由别的本体格决定。
            var placement = localLayout.PlacedCards.Single(entry => entry.CardId == id);
            var from = placement.Position.Value;
            var to = BackpackCoordinates.ToPosition(new(destination.Min(c => c.X), destination.Min(c => c.Y)));
            foreach (var cell in oldCells) cardByCell.Remove(cell);
            foreach (var cell in destination)
                if (!HasManaDust(cell)) RemoveManaAt(cell);
            Occupy(id, destination);
            placement.Position = to;
            placement.OccupiedCells = [.. placementsByCard[id]];
            Owner?.Scene?.MarkPresentationEffect();

            // 占格和扫描状态已提交。从被位移一侧报告结果。
            var moved = new APIContext { Caster = card.Owner, SourceCard = card, Scene = card.Scene };
            // 监听可能晚于下一次位移。快照保留提交时的参照卡和目标卡完整占格。
            moved.EventPlacements = SnapshotPlacements();
            moved.PreviousCells = oldCells;
            moved.Set("MovedCard", card);
            // 位移事件对 Lua 沿用方向名，脚本仍可直接和 "Right" 等字符串比较。
            moved.Set("Direction", direction.ToString());
            moved.Set("OldX", from.X);
            moved.Set("OldY", from.Y);
            moved.Set("NewX", to.X);
            moved.Set("NewY", to.Y);
            var scene = moved.Scene;
            scene.TriggerEvent("OnCardDisplaced", moved);
            if (mover != null && !ReferenceEquals(mover, moved.Caster))
            {
                // 同一次位移的坐标和目标相同，发起方事件使用发起者的身份。
                var displacedOther = moved.CopyForEvent();
                displacedOther.Caster = mover;
                displacedOther.SourceCard = sourceCard;
                scene.TriggerEvent("OnDisplaceOtherCard", displacedOther);
            }
            return true;
        }

        // Occupy 始终换入新只读列表，事件只需复制索引，后续滑移不会改写旧格。
        internal IReadOnlyDictionary<int, IReadOnlyList<BackpackCell>> SnapshotPlacements() =>
            new Dictionary<int, IReadOnlyList<BackpackCell>>(placementsByCard);

        // 入场与部署都按公开锚点逐行尝试。每次投影整张初始卡形，外接框左上角可以是空格。
        private IEnumerable<(BackpackPosition Position, List<BackpackCell> Cells)> LegalPlacements(
            List<BackpackCell> shape, bool allowMana)
        {
            int bottom = shape.Max(cell => cell.Y);
            for (int y = 1; y <= Height - bottom; y++)
            for (int x = 1; x <= Width; x++)
            {
                var position = new BackpackPosition(x, y);
                var cells = BackpackCoordinates.GetCells(position, shape, localLayout.MainOrigin);
                if (CanPlace(cells, allowMana)) yield return (position, cells);
            }
        }

        /// <summary>先在全盘找纯空位。只有没有纯空位时，才允许灵元和软尘让位。</summary>
        public IReadOnlyList<BackpackCell> FindPlacement(Card card, bool replaceMana)
        {
            List<BackpackCell> firstWithMana = null;
            foreach (var (_, cells) in LegalPlacements(card.BaseData.Shape, replaceMana))
            {
                if (!cells.Any(manaByCell.ContainsKey)) return cells.AsReadOnly();
                firstWithMana ??= cells;
            }
            return firstWithMana?.AsReadOnly();
        }

        /// <summary>原子地插入整张卡，返回实际被替代的灵元位置；不拆格或移动其他卡。</summary>
        public IReadOnlyList<BackpackCell> Insert(Card card, bool replaceMana)
        {
            NpcSystemCard.ValidateCard(card);
            if (placementsByCard.ContainsKey(card.Id)) throw new InvalidOperationException("卡牌已在背包中。");
            var cells = FindPlacement(card, replaceMana) ?? throw new InvalidOperationException($"无法容纳完整卡牌形状：{card.DefineId}。布局违反完整放置的设计约束，请修正数据。");
            var position = BackpackCoordinates.ToPosition(new(cells.Min(c => c.X), cells.Min(c => c.Y)));
            var replaced = InsertAt(card, position, cells);
            return Array.AsReadOnly(replaced.Select(pair => pair.Key).ToArray());
        }

        /// <summary>随机部署返回所有合法锚点。定向部署只取整牌在该侧、与参照共线的落点，允许跳过阻挡。</summary>
        internal IReadOnlyList<BackpackPosition> FindPlacementAnchors(List<BackpackCell> shape, StageCardSlideType direction,
            IReadOnlyList<BackpackCell> reference)
        {
            if (!ShapeDefine.HasValidBody(shape)) return [];
            var legal = LegalPlacements(shape, allowMana: true);
            if (direction == StageCardSlideType.Random) return legal.Select(p => p.Position).ToArray();

            int side = Array.IndexOf(FixedDirections, direction);
            if (side < 0 || reference is not { Count: > 0 }) return [];

            // 将三条轴分别转成横向。反向只翻转远近，左右同距仍按从上到下选。
            (int Along, int Line) Local(BackpackCell cell)
            {
                var (q, r) = BackpackCoordinates.ToAxial(cell, localLayout.MainOrigin);
                for (int i = 0; i < side % 3; i++) (q, r) = (q + r, -q);
                int column = q + (r >> 1);
                return (side < 3 ? column : -column, r);
            }

            var source = reference.Select(Local).ToArray();
            int edge = source.Max(c => c.Along);
            var lines = source.Select(c => c.Line).ToHashSet();
            return (from p in legal
                    let cells = p.Cells.Select(Local).ToArray()
                    let near = cells.Min(c => c.Along)
                    where near > edge && cells.Any(c => lines.Contains(c.Line))
                    orderby near, cells.Min(c => c.Line)
                    select p.Position).ToArray();
        }

        /// <summary>重新检查候补和整张卡的占格，确认后提交位置并清除落点上的资源。</summary>
        internal bool TryInsertDeployed(StageCard card, BackpackPosition position,
            out IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> replaced)
        {
            replaced = [];
            if (!selectedCards.Reserve.Contains(card.Id) || placementsByCard.ContainsKey(card.Id) ||
                position.X < 1 || position.Y < 1 || position.X > Width || position.Y > Height) return false;
            if (!ShapeDefine.HasValidBody(card.BaseData.Shape)) return false;
            var cells = NpcSystemBackpack.CellsFromPosition(card, position, mainOrigin: localLayout.MainOrigin);
            if (!CanPlace(cells, allowMana: true)) return false;

            replaced = InsertAt(card, position, cells);
            return true;
        }

        // 初始摆放、滑移、部署和插入只更新这张卡。占格按行列保存，末格按本轮的访问顺序取。
        private void Occupy(int id, IEnumerable<BackpackCell> cells)
        {
            var placed = cells.OrderBy(c => c.Y).ThenBy(c => c.X).ToArray();
            placementsByCard[id] = Array.AsReadOnly(placed);
            foreach (var cell in placed) cardByCell.Add(cell, id);
            bool passed = placed.Any(c => ScanOrder[c] <= ScannedIndex);
            scanEnds[id] = (placed.MaxBy(c => ScanOrder[c]), passed ? Round + 1 : Round);
        }

        /// <summary>按投影后的真实占格检查边界、空洞和阻挡。滑移可覆盖本卡旧格。</summary>
        private bool CanPlace(IReadOnlyList<BackpackCell> cells, bool allowMana, int? ignoredCardId = null)
        {
            foreach (var cell in cells)
                if (!IsValid(cell) ||
                    (cardByCell.TryGetValue(cell, out int occupant) && occupant != ignoredCardId) ||
                    (!allowMana && manaByCell.ContainsKey(cell)))
                    return false;
            return true;
        }

        private IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> InsertAt(Card card, BackpackPosition position,
            IReadOnlyList<BackpackCell> cells)
        {
            NpcSystemBackpack.SetPosition(localLayout, card, position, BackpackRotation.None);
            var replaced = RemoveManaFromCells(cells);
            Occupy(card.Id, cells);
            // 运行时摆放和卡组都只写入局内副本。
            selectedCards.Reserve.Remove(card.Id);
            if (!selectedCards.Field.Contains(card.Id)) selectedCards.Field.Add(card.Id);
            if (!selectedCards.AllCardIds.Contains(card.Id))
            {
                selectedCards.AllCardIds.Add(card.Id);
                selectedCards.AllCards.Add(card);
            }
            return replaced;
        }

        /// <summary>移除场上卡的摆放和上场记录。召回时同时清理原占格上的资源。</summary>
        internal IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> RemoveCard(int cardId, bool clearMana = false)
        {
            if (IsMainCard(cardId) || IsVitalCard(cardId))
                throw new InvalidOperationException("主功法或本命物固定卡不能移除。");
            if (!placementsByCard.Remove(cardId, out var cells)) return [];
            IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> removed = clearMana ? RemoveManaFromCells(cells) : [];
            scanEnds.Remove(cardId);
            foreach (var cell in cells) cardByCell.Remove(cell);
            localLayout.PlacedCards.RemoveAll(entry => entry.CardId == cardId);
            selectedCards.Field.Remove(cardId);
            return removed;
        }
    }
}
