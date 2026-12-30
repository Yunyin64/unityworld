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

        /// <summary>尝试沿选定方向滑动卡牌。选卡预查只判断首步能否落位，不抽方向也不修改场地。</summary>
        internal bool TrySlide(StageCard card, StageCardSlideType direction, StageNpc mover, StageCard sourceCard,
            bool checkOnly = false)
        {
            if (!ReferenceEquals(card?.Owner?.Backpack, this)) return false;
            var id = card.Id;
            if (card.IsFixed || card.IsMainCard() || card.IsVitalCard() || card.IsRooted || card.IsPending ||
                !placementsByCard.TryGetValue(id, out var oldCells)) return false;

            var placement = localLayout.PlacedCards.Single(entry => entry.CardId == id);
            var from = placement.Position.Value;
            var start = BackpackCoordinates.ToAxial(BackpackCoordinates.ToCell(from), MainOrigin);
            // 从实际占格保留当前朝向。每步只试一个中心，允许与自身旧格重叠。
            var body = oldCells.Select(cell =>
            {
                var (q, r) = BackpackCoordinates.ToAxial(cell, MainOrigin);
                return new BackpackCell(q - start.Q, r - start.R);
            }).ToArray();
            bool OccupiedByOther(BackpackCell cell) => cardByCell.TryGetValue(cell, out int occupant) && occupant != id;
            BackpackPosition? Project(int dq, int dr)
            {
                var at = BackpackCoordinates.ToPosition(BackpackCoordinates.FromAxial((start.Q + dq, start.R + dr), MainOrigin));
                return BackpackCoordinates.FindPlacements(localLayout.Cells, body, OccupiedByOther, MainOrigin,
                    BackpackPlacementRule.AllowResources, at: at).Any() ? at : null;
            }

            BackpackPosition? Step(StageCardSlideType move, int distance)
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

            if (direction is StageCardSlideType.Random or StageCardSlideType.Outward)
            {
                IEnumerable<StageCardSlideType> directions = FixedDirections;
                if (direction == StageCardSlideType.Outward)
                {
                    if (sourceCard == card || sourceCard?.Owner != card.Owner) return false;
                    var reference = GetCardCells(sourceCard.Id);
                    directions = directions.Where(side => HasSharedEdge(reference, oldCells, side.ToString()));
                }
                // 每条能走第一步的射线一票，和滑动距离无关。
                var available = directions.Where(candidate => Step(candidate, 1) != null).ToArray();
                if (available.Length == 0) return false;
                if (checkOnly) return true;
                direction = available.Length == 1 ? available[0] : available[card.Scene.Soul.Random(0, available.Length)];
            }

            if (Step(direction, 1) is not { } to) return false;
            if (checkOnly) return true;
            for (int distance = 2; Step(direction, distance) is { } next; distance++)
                to = next;

            // 只提交终点。所有本体格和中心使用同一轴向位移。
            var destination = BackpackCoordinates.GetCells(to, body, MainOrigin);
            foreach (var cell in oldCells) cardByCell.Remove(cell);
            foreach (var cell in destination)
                if (!HasManaDust(cell)) RemoveManaAt(cell);
            Occupy(id, destination);
            placement.Position = to;
            placement.OccupiedCells = [.. placementsByCard[id]];
            card.Scene?.RecordSlide(card, from, to, oldCells);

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

        /// <summary>用本场卡牌和资源索引查询完整落点，查询本身不消耗随机数。</summary>
        public IEnumerable<BackpackPosition> FindPlacements(IReadOnlyList<BackpackCell> shape,
            BackpackPlacementRule rule = BackpackPlacementRule.EmptyOnly, BackpackPosition? at = null) =>
            BackpackCoordinates.FindPlacements(localLayout.Cells, shape, cardByCell.ContainsKey,
                MainOrigin, rule, manaByCell.ContainsKey, at);

        private BackpackPosition? SelectPlacement(Card card, bool replaceMana, bool random)
        {
            var rule = replaceMana ? BackpackPlacementRule.PreferEmpty : BackpackPlacementRule.EmptyOnly;
            var positions = FindPlacements(card.BaseData.Shape, rule);
            if (!random) return positions.Select(p => (BackpackPosition?)p).FirstOrDefault();
            var choices = positions.ToArray();
            if (choices.Length == 0) return null;
            return choices[choices.Length == 1 ? 0 : Owner.Scene.RandomIndex(choices.Length)];
        }

        /// <summary>预查时返回首个可用位置的本体格。伤口只在实际插入时随机选位。</summary>
        public IReadOnlyList<BackpackCell> FindPlacement(Card card, bool replaceMana) =>
            SelectPlacement(card, replaceMana, random: false) is { } at
                ? BackpackCoordinates.GetCells(at, card.BaseData.Shape, MainOrigin).AsReadOnly() : null;

        /// <summary>原子地插入整张卡，返回实际被替代的灵元位置；不拆格或移动其他卡。</summary>
        public IReadOnlyList<BackpackCell> Insert(Card card, bool replaceMana) =>
            Array.AsReadOnly(InsertWithResources(card, replaceMana).Select(pair => pair.Key).ToArray());

        // 战中入场还需要被替代的元素，直接复用实际腾格的结果。
        internal IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> InsertWithResources(Card card, bool replaceMana)
        {
            if (placementsByCard.ContainsKey(card.Id)) throw new InvalidOperationException("卡牌已在背包中。");
            var position = SelectPlacement(card, replaceMana, random: card.IsWound)
                ?? throw new InvalidOperationException($"无法容纳完整卡牌形状：{card.DefineId}。布局违反完整放置的设计约束，请修正数据。");
            var cells = BackpackCoordinates.GetCells(position, card.BaseData.Shape, MainOrigin);
            return InsertAt(card, position, cells);
        }

        /// <summary>随机部署返回所有合法中心。定向部署只取整牌在该侧、与参照共线的落点，允许跳过阻挡。</summary>
        internal IReadOnlyList<BackpackPosition> FindPlacementAnchors(List<BackpackCell> shape, StageCardSlideType direction,
            IReadOnlyList<BackpackCell> reference)
        {
            if (!ShapeDefine.HasValidBody(shape)) return [];
            var legal = FindPlacements(shape, BackpackPlacementRule.AllowResources);
            if (direction == StageCardSlideType.Random) return legal.ToArray();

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
                    let cells = BackpackCoordinates.GetCells(p, shape, MainOrigin).Select(Local).ToArray()
                    let near = cells.Min(c => c.Along)
                    where near > edge && cells.Any(c => lines.Contains(c.Line))
                    orderby near, cells.Min(c => c.Line)
                    select p).ToArray();
        }

        /// <summary>重新检查候补和整张卡的占格，确认后提交位置并清除落点上的资源。</summary>
        internal bool TryInsertDeployed(StageCard card, BackpackPosition position,
            out IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> replaced)
        {
            replaced = [];
            if (!selectedCards.Reserve.Contains(card.Id) || placementsByCard.ContainsKey(card.Id)) return false;
            if (!ShapeDefine.HasValidBody(card.BaseData.Shape)) return false;
            if (!FindPlacements(card.BaseData.Shape, BackpackPlacementRule.AllowResources, at: position).Any()) return false;
            var cells = NpcSystemBackpack.CellsFromPosition(card, position, mainOrigin: localLayout.MainOrigin);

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
