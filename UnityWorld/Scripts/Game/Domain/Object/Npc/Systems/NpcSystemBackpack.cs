using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>管理 NPC 的空间和摆放；卡牌分组、装备和主功法标记仍保存在 NpcCardData。</summary>
    public class NpcSystemBackpack : NpcSystemBase<NpcBackpackData>
    {
        /// <summary>按角色编号保存的备战布局</summary>
        protected override Dictionary<int, NpcBackpackData> _dataTable { get; set; } = new();
        /// <summary>出生时注册独立的空装配。</summary>
        public override void OnEntityBorn(BirthContext context) => Register(context.MainNpc, new NpcBackpackData());
        /// <summary>普通装配不驱动战斗时钟。</summary>
        public override void OnTick(Npc npc, float deltaTime) { }
        /// <summary>世界结束时释放装配。</summary>
        public void Clear() => _dataTable.Clear();

        /// <summary>根据锚点和最终朝向生成排序后的实际占格。</summary>
        public static List<BackpackCell> CellsFromPosition(Card card, BackpackPosition position, BackpackRotation rotation = BackpackRotation.None,
            BackpackCell mainOrigin = default)
        {
            var body = BackpackCoordinates.Rotate(card.BaseData.Shape, card.BaseData.Shape, rotation);
            // 本命物候选可伸到主包左上方，合成布局后才校验公开坐标。
            var anchor = new BackpackCell(checked(position.X - 1), checked(position.Y - 1));
            return BackpackCoordinates.GetCells(anchor, body, body, mainOrigin)
                .OrderBy(cell => cell.Y).ThenBy(cell => cell.X).ToList();
        }

        /// <summary>复制已上场卡的占格索引，按持有卡顺序返回。</summary>
        public static Dictionary<int, List<BackpackCell>> GetPlacements(NpcBackpackData data, NpcCardData cards)
        {
            var field = cards.Field.ToHashSet();
            var cells = data.PlacedCards.Where(entry => entry.Position.HasValue && field.Contains(entry.CardId))
                .ToDictionary(entry => entry.CardId, entry => entry.OccupiedCells);
            return cards.AllCards.Where(card => cells.ContainsKey(card.Id))
                .ToDictionary(card => card.Id, card => new List<BackpackCell>(cells[card.Id]));
        }

        internal static List<int> ResolveEquipment(NpcBackpackData layout, NpcCardData cards,
            Dictionary<int, List<BackpackCell>>? placements = null)
        {
            if (layout.Path == PracticePath.None) return cards.EquippedFaBao.Where(id => !cards.Reserve.Contains(id)).Distinct().ToList();
            if (layout.Path != PracticePath.Wu) return [];
            var slots = layout.EquipmentCells.ToHashSet();
            return (placements ?? GetPlacements(layout, cards)).Where(entry => entry.Value.Any(slots.Contains) &&
                EquipMgr.Instance.GetById(entry.Key) != null).Select(entry => entry.Key).ToList();
        }

        private void ApplyPlacement(Npc npc, NpcCardData cards, NpcBackpackData layout,
            Action<NpcBackpackData>? beforeCommit)
        {
            CheckFixedCards(cards, GetData(npc.Id), layout);
            var placements = GetPlacements(layout, cards);
            var previous = cards.EquippedFaBao.ToHashSet();
            var active = ResolveEquipment(layout, cards, placements);
            var returning = cards.AllCards.Where(card => card.IsZhaoShi &&
                !active.Contains(card.ParentCardId)).Select(card => card.Id).ToHashSet();
            cards.Field.RemoveAll(returning.Contains);
            layout.PlacedCards.RemoveAll(entry => returning.Contains(entry.CardId));
            foreach (var id in previous.Except(active)) NpcMgr.Instance.CardSystem.UnequipFaBao(cards, id);

            // 用候选摆放直接建占格，招式在同一份占格上找位置。
            var occupied = new HashSet<BackpackCell>();
            foreach (var (id, cells) in placements)
            {
                if (returning.Contains(id)) continue;
                var card = RequireCard(cards, id);
                if (cells.Any(cell => !layout.Cells.ContainsKey((cell.X, cell.Y))))
                    throw new InvalidOperationException($"卡 {card.DisplayName} 位置 {layout.GetPosition(id)} 越出背包有效空间。");
                if (cells.Any(cell => !occupied.Add(cell)))
                    throw new InvalidOperationException($"卡 {card.DisplayName} 位置 {layout.GetPosition(id)} 与其他卡重叠。");
            }

            var ownedIds = cards.AllCardIds.ToHashSet();
            try
            {
                if (layout.Path == PracticePath.Wu)
                {
                    foreach (var id in active.Except(previous))
                    foreach (var form in NpcMgr.Instance.CardSystem.EquipFaBao(cards, id))
                    {
                        if (layout.GetPosition(form.Id).HasValue) continue;
                        NpcSystemCard.ValidateCard(form);
                        var position = layout.Cells.Values.Select(BackpackCoordinates.ToPosition).FirstOrDefault(candidate =>
                            CellsFromPosition(form, candidate, mainOrigin: layout.MainOrigin).All(cell => layout.Cells.ContainsKey((cell.X, cell.Y)) && !occupied.Contains(cell)));
                        if (position == default) throw new InvalidOperationException($"没有空位摆放招式 {form.DisplayName}。");
                        occupied.UnionWith(CellsFromPosition(form, position, mainOrigin: layout.MainOrigin));
                        cards.Reserve.Remove(form.Id);
                        if (!cards.Field.Contains(form.Id)) cards.Field.Add(form.Id);
                        SetPosition(layout, form, position);
                    }
                }

                beforeCommit?.Invoke(layout);
                Commit(npc, cards, layout);
            }
            catch
            {
                // 失败时丢弃候选，撤销此次创建的招式实例。
                foreach (var id in cards.AllCardIds.Except(ownedIds)) CardMgr.Instance.UnregisterCard(id);
                throw;
            }
        }

        /// <summary>复制出战选择和布局，作为待校验的编辑数据</summary>
        private (NpcCardData Cards, NpcBackpackData Layout) BeginEdit(Npc npc)
        {
            var cards = NpcMgr.Instance.CardSystem.GetWorldData(npc);
            // 只复制选择标记及布局；不改动或复制整仓库的卡实例。
            return (cards.CloneSelection(), GetData(npc.Id).Clone());
        }

        /// <summary>提交出战选择和布局。</summary>
        internal void Commit(Npc npc, NpcCardData cards, NpcBackpackData layout)
        {
            NpcMgr.Instance.CardSystem.Register(npc, cards);
            Register(npc, layout);
        }

        /// <summary>在候选布局中先还原位，再从各伤口剩余的完整合法落点中抽选。</summary>
        internal static bool PlacePendingWounds(NpcCardData cards, NpcBackpackData layout, Func<int, int> randomIndex)
        {
            if (layout.PendingWounds.Count == 0 || !cards.MainGongFaCardId.HasValue) return false;
            var occupied = GetPlacements(layout, cards).Values.SelectMany(cells => cells).ToHashSet();
            var pending = cards.AllCards.Where(card => layout.PendingWounds.ContainsKey(card.Id)).ToArray();
            bool Fits(Card card, BackpackPosition position) =>
                position.X > 0 && position.Y > 0 &&
                CellsFromPosition(card, position, mainOrigin: layout.MainOrigin).All(cell => layout.Cells.ContainsKey((cell.X, cell.Y)) && !occupied.Contains(cell));
            void Place(Card card, BackpackPosition position)
            {
                occupied.UnionWith(CellsFromPosition(card, position, mainOrigin: layout.MainOrigin));
                layout.PendingWounds.Remove(card.Id);
                cards.Reserve.Remove(card.Id);
                if (!cards.Field.Contains(card.Id)) cards.Field.Add(card.Id);
                // 和 Fits 使用同一初始卡形，行奇偶取自当前主包原点。
                SetPosition(layout, card, position, BackpackRotation.None);
            }

            int before = layout.PendingWounds.Count;
            foreach (var card in pending)
            {
                if (layout.PendingWounds[card.Id] is not { } origin) continue;
                var position = BackpackCoordinates.ToPosition(new(origin.X + layout.MainOrigin.X, origin.Y + layout.MainOrigin.Y));
                if (Fits(card, position)) Place(card, position);
            }
            foreach (var card in pending.Where(card => layout.PendingWounds.ContainsKey(card.Id)))
            {
                var positions = (from y in Enumerable.Range(1, layout.Height)
                                 from x in Enumerable.Range(1, layout.Width)
                                 let position = new BackpackPosition(x, y)
                                 where Fits(card, position)
                                 select position).ToArray();
                if (positions.Length > 0)
                    Place(card, positions[positions.Length == 1 ? 0 : randomIndex(positions.Length)]);
            }
            return layout.PendingWounds.Count < before;
        }

        /// <summary>校验窗口给出的最终配装，通过后登记新增招式并一次写回。</summary>
        public (bool Success, List<string> Issues) SaveDraft(Npc npc, NpcCardData cards, NpcBackpackData layout,
            IEnumerable<(int Id, int ParentId, string DefineId)> newForms, bool replenishWounds = false,
            IReadOnlyDictionary<int, int>? splitSources = null)
        {
            var cardSystem = NpcMgr.Instance.CardSystem;
            var currentCards = cardSystem.GetWorldData(npc);
            var previousPath = GetData(npc.Id).Path;
            splitSources ??= new Dictionary<int, int>();
            if (!currentCards.AllCardIds.ToHashSet().SetEquals(cards.AllCardIds.Except(splitSources.Keys)))
                throw new InvalidOperationException("角色持有的卡牌已变化，请重新打开功法背包。");

            cards = cards.CloneSelection();
            layout = layout.Clone();
            var sourceStacks = new List<(Card Card, int Remaining)>();
            foreach (var group in splitSources.GroupBy(pair => pair.Value))
            {
                var source = RequireCard(currentCards, group.Key);
                var remaining = RequireCard(cards, source.Id);
                var splits = group.Select(pair => RequireCard(cards, pair.Key)).ToArray();
                if (!source.CanSplitStack || source.GetStack() > source.GetStackMax() || remaining.GetStack() <= 0 ||
                    remaining.GetStack() + splits.Sum(card => (long)card.GetStack()) != source.GetStack() ||
                    splits.Any(card => card.Id >= 0 || card.GetStack() <= 0 || card.DefineId != source.DefineId ||
                        !card.BaseData.MatchesStackDefinition(source.BaseData)))
                    throw new InvalidOperationException($"物品 {source.DisplayName} 的份数或状态已变化，请重新拆分。");
                sourceStacks.Add((source, remaining.GetStack()));
            }

            // 校验时只需要卡的基础数据，待保存通过才分配正式编号。
            var forms = newForms.Select(form => new DraftFormCard(form.Id, form.ParentId,
                CardDefineMgr.Instance.Get(form.DefineId) ?? throw new InvalidOperationException($"找不到招式 {form.DefineId}。"))).ToArray();
            foreach (var form in forms) cardSystem.GainCard(cards, form);
            var validation = ValidationMgr.Instance!;
            var result = validation.Validate("保存配装",
                () =>
                {
                    try { CheckFixedCards(cards, GetData(npc.Id), layout); }
                    catch (InvalidOperationException error) { return (false, [error.Message]); }
                    if (cards.MainGongFaCardId.HasValue && !MatchesSpace(npc, layout, cards))
                        return (false, ["配装草稿的空间与主功法和本命物不符。"]);
                    return (true, []);
                },
                () => validation.Backpack.ValidateLoadout(npc, layout, cards, allowEmpty: true, replenishWounds: replenishWounds));
            if (!result.Success) return result;

            if (replenishWounds && !PlacePendingWounds(cards, layout, count => npc.Soul.Random(0, count)))
                return (false, ["背包暂时没有可用于补入伤势的合法落点。"]);

            var created = new List<int>();
            try
            {
                foreach (var (id, sourceId) in splitSources)
                {
                    var card = CardMgr.Instance.CreateSplit(RequireCard(currentCards, sourceId), RequireCard(cards, id).GetStack());
                    created.Add(card.Id);
                    cards.AllCards[cards.AllCards.FindIndex(held => held.Id == id)] = card;
                    cards.AllCardIds[cards.AllCardIds.IndexOf(id)] = card.Id;
                    int fieldIndex = cards.Field.IndexOf(id);
                    if (fieldIndex >= 0) cards.Field[fieldIndex] = card.Id;
                    int reserveIndex = cards.Reserve.IndexOf(id);
                    if (reserveIndex >= 0) cards.Reserve[reserveIndex] = card.Id;
                    if (layout.PlacedCards.Find(entry => entry.CardId == id) is { } placement) placement.CardId = card.Id;
                }
                foreach (var (source, _) in sourceStacks)
                    cards.AllCards[cards.AllCards.FindIndex(card => card.Id == source.Id)] = source;

                foreach (var form in forms)
                {
                    var card = CardMgr.Instance.InstantiateFromDefine(form.Definition);
                    created.Add(card.Id);
                    card.ParentCardId = form.ParentCardId;
                    cards.AllCards[cards.AllCards.IndexOf(form)] = card;
                    cards.AllCardIds[cards.AllCardIds.IndexOf(form.Id)] = card.Id;
                    cards.Field[cards.Field.IndexOf(form.Id)] = card.Id;
                    layout.PlacedCards.Single(entry => entry.CardId == form.Id).CardId = card.Id;
                }
                Commit(npc, cards, layout);
                foreach (var (source, remaining) in sourceStacks) source.BaseData.Stack = remaining;
            }
            catch
            {
                foreach (int id in created) CardMgr.Instance.UnregisterCard(id);
                throw;
            }
            var cultivation = NpcMgr.Instance.CultivationSystem;
            if (previousPath != layout.Path) cultivation.SyncPracticePath(npc, layout.Path);
            if (cards.MainGongFaCardId is int mainId && currentCards.MainGongFaCardId != mainId)
                cultivation.SelectMainForPracticeIfEmpty(npc, mainId);
            return (true, []);
        }

        private sealed class DraftFormCard : Card
        {
            public CardDefine Definition { get; }
            public override CardBaseData BaseData { get; }

            public DraftFormCard(int id, int parentId, CardDefine definition)
            {
                Id = id; ParentCardId = parentId; DefineId = definition.ID; DisplayName = definition.DisplayName;
                Definition = definition;
                BaseData = CardMgr.CreateBaseData(definition);
            }
        }

        /// <summary>取得指定持有卡，不存在时抛出异常</summary>
        private static Card RequireCard(NpcCardData cards, int cardId) => cards.AllCards.SingleOrDefault(card => card.Id == cardId)
            ?? throw new InvalidOperationException($"未持有卡 {cardId}。");

        // 主功法实例决定出战规则，当前修炼进度由独立的修炼系统管理。
        internal static CultivationDefine GetMainDefinition(NpcCardData cards)
        {
            if (cards.MainGongFaCardId is not int mainId) throw new InvalidOperationException("背包必须显式选择一张已持有的主功法卡。");
            var card = RequireCard(cards, mainId);
            var gongFa = GongFaMgr.Instance.GetById(mainId);
            var define = gongFa?.DefineId == card.DefineId ? CultivationDefineMgr.Instance.Get(card.DefineId) : null;
            if (define == null) throw new InvalidOperationException($"主功法 {mainId} 没有有效功法绑定。");
            return define;
        }

        // 主功法定原包。各本命物独立与原包接合，扩展交叠后的格子只算一次。
        /// <summary>计算与原主包共边的本命物本体和包外扩展格。</summary>
        public static (List<BackpackCell> Body, List<BackpackCell> Expansion)? JoinVitalItem(
            BackpackLevelDefine main, BackpackCell origin, BackpackPosition position,
            IReadOnlyList<BackpackCell> bodyShape, IReadOnlyList<BackpackCell> expansionShape)
        {
            bool InMain(long x, long y) => x >= origin.X && x < (long)origin.X + main.Width &&
                y >= origin.Y && y < (long)origin.Y + main.Height;
            var anchor = new BackpackCell(checked(position.X - 1), checked(position.Y - 1));
            var expansion = BackpackCoordinates.GetCells(anchor, bodyShape, expansionShape, origin)
                .Where(cell => !InMain(cell.X, cell.Y)).ToList();
            if (expansion.Count == 0) return null;
            var body = BackpackCoordinates.GetCells(anchor, bodyShape, bodyShape, origin);
            // 同一张本命物转到任意一侧，接边都以原主包的错行基准判断。
            foreach (var cell in body.Concat(expansion))
            {
                if (InMain(cell.X, cell.Y)) continue;
                for (int direction = 0; direction < 6; direction++)
                {
                    var neighbor = BackpackCoordinates.Neighbor(cell, direction, origin);
                    if (InMain(neighbor.X, neighbor.Y)) return (body, expansion);
                }
            }
            return null;
        }

        /// <summary>合成主包和本命物的有效格，返回坐标归一化产生的位移。</summary>
        public static BackpackCell ComposeSpace(NpcBackpackData layout, BackpackLevelDefine main,
            IEnumerable<(List<BackpackCell> Body, List<BackpackCell> Expansion)> attachments)
        {
            var origin = layout.MainOrigin;
            BackpackCell FromMain(BackpackCell cell) => new(checked(cell.X + origin.X), checked(cell.Y + origin.Y));
            var cells = main.GetValidCells().Select(FromMain).ToDictionary(cell => (cell.X, cell.Y));
            foreach (var cell in main.MainCardCells.Select(FromMain))
                cells[(cell.X, cell.Y)] = cells[(cell.X, cell.Y)] with { IsMainCard = true };
            if (layout.Path == PracticePath.Wu)
                foreach (var cell in main.EquipmentCells.Select(FromMain))
                    cells[(cell.X, cell.Y)] = cells[(cell.X, cell.Y)] with { IsEquipCell = true };

            foreach (var (body, expansion) in attachments)
            {
                foreach (var cell in expansion)
                {
                    var position = (cell.X, cell.Y);
                    cells[position] = cells.GetValueOrDefault(position, cell) with { IsExpansionCell = true };
                }
                foreach (var cell in body)
                {
                    var position = (cell.X, cell.Y);
                    cells[position] = cells.GetValueOrDefault(position, cell) with { IsVitalCard = true };
                }
            }
            int minX = cells.Keys.Min(cell => cell.X), minY = cells.Keys.Min(cell => cell.Y);
            BackpackCell Normalize(BackpackCell cell) => cell with
            {
                X = checked(cell.X - minX),
                Y = checked(cell.Y - minY)
            };
            layout.Cells = cells.Values.OrderBy(cell => cell.Y).ThenBy(cell => cell.X)
                .Select(Normalize).ToDictionary(cell => (cell.X, cell.Y));
            layout.Width = checked(cells.Keys.Max(cell => cell.X) - minX + 1);
            layout.Height = checked(cells.Keys.Max(cell => cell.Y) - minY + 1);
            layout.MainOrigin = Normalize(origin);
            return new(checked(-minX), checked(-minY));
        }

        /// <summary>判断卡牌类型能否作为本命物。</summary>
        public static bool CanBeVitalItem(IEnumerable<string> keywords)
            // 符箓结算后必须能召回，本命物会锁定占格。
            => !keywords.Any(keyword => keyword is "Consume" or "Temp" or "ZhaoShi" or "Wound" or "FuLu");

        /// <summary>按占格的本命标记识别卡牌。扩展格上的普通卡不带本命标记。</summary>
        public static bool IsVitalCard(NpcBackpackData layout, IReadOnlyList<BackpackCell> cells)
            => cells.Count > 0 && cells.All(cell => layout.Cells.TryGetValue((cell.X, cell.Y), out var tile) && tile.IsVitalCard);

        private static void RebuildSpace(NpcBackpackData layout, NpcCardData cards, BackpackLevelDefine main,
            IReadOnlySet<int> vitalIds, int? editedCardId = null)
        {
            var attachments = new List<(List<BackpackCell> Body, List<BackpackCell> Expansion)>();
            if (layout.Path == PracticePath.Hun)
            {
                foreach (var entry in layout.PlacedCards)
                {
                    if ((!vitalIds.Contains(entry.CardId) && entry.CardId != editedCardId) ||
                        entry.CardId == cards.MainGongFaCardId || entry.Position is not { } position) continue;
                    var card = RequireCard(cards, entry.CardId);
                    if (card.BaseData.ExpansionCells.Count == 0 || !CanBeVitalItem(card.BaseData.Keywords)) continue;
                    var body = card.BaseData.Shape;
                    var attachment = JoinVitalItem(main, layout.MainOrigin, position,
                        BackpackCoordinates.Rotate(body, body, entry.Rotation),
                        BackpackCoordinates.Rotate(body, card.BaseData.ExpansionCells, entry.Rotation));
                    if (attachment.HasValue) attachments.Add(attachment.Value);
                    else if (entry.CardId != editedCardId)
                        throw new InvalidOperationException($"本命物 {card.DisplayName} 无法与原主包共边。");
                }
            }
            var shift = ComposeSpace(layout, main, attachments);
            if (shift != default)
                foreach (var entry in layout.PlacedCards)
                    if (entry.Position is { } position)
                        SetPosition(layout, RequireCard(cards, entry.CardId),
                            new(checked(position.X + shift.X), checked(position.Y + shift.Y)), entry.Rotation);
        }

        private static HashSet<int> FindVitalItems(NpcBackpackData layout, NpcCardData cards)
            => layout.Path == PracticePath.Hun && layout.Cells.Values.Any(cell => cell.IsVitalCard)
                ? GetPlacements(layout, cards).Where(entry => IsVitalCard(layout, entry.Value)).Select(entry => entry.Key).ToHashSet()
                : [];

        // 玩家可以编辑摆放，不能改写主功法、本命物或装备格提供的空间。
        private static bool MatchesSpace(Npc npc, NpcBackpackData layout, NpcCardData cards)
        {
            var method = GetMainDefinition(cards);
            var expected = layout.Clone();
            expected.Path = npc.GetNpcType() == NpcTypes.NpcType.Human ? method.PathType : PracticePath.None;
            RebuildSpace(expected, cards, method.GetBackpackDefinition(cards.MainGongFaLevel), FindVitalItems(layout, cards));
            return expected.Path == layout.Path && expected.MainOrigin == layout.MainOrigin &&
                expected.Width == layout.Width && expected.Height == layout.Height && expected.Cells.Count == layout.Cells.Count &&
                expected.Cells.All(pair => layout.Cells.TryGetValue(pair.Key, out var cell) && cell == pair.Value &&
                    cell.IsMainCard == pair.Value.IsMainCard && cell.IsEquipCell == pair.Value.IsEquipCell &&
                    cell.IsVitalCard == pair.Value.IsVitalCard && cell.IsExpansionCell == pair.Value.IsExpansionCell);
        }

        /// <summary>一起更新候选布局中的锚点、朝向和实际占格。</summary>
        public static void SetPosition(NpcBackpackData layout, Card card, BackpackPosition position, BackpackRotation? rotation = null)
        {
            var entry = layout.PlacedCards.SingleOrDefault(item => item.CardId == card.Id);
            var direction = rotation ?? entry?.Rotation ?? BackpackRotation.None;
            var occupied = CellsFromPosition(card, position, direction, layout.MainOrigin);
            if (entry == null)
                layout.PlacedCards.Add(new() { CardId = card.Id, Position = position, Rotation = direction, OccupiedCells = occupied });
            else
            {
                entry.Position = position;
                entry.Rotation = direction;
                entry.OccupiedCells = occupied;
            }
        }

        /// <summary>已落位的固定卡锁住相对主包的占格和朝向。</summary>
        public static void CheckFixedCards(NpcCardData cards, NpcBackpackData previous, NpcBackpackData next)
        {
            foreach (var card in cards.AllCards.Where(card => card.IsFixed))
            {
                var entry = previous.PlacedCards.Find(item => item.CardId == card.Id);
                if (entry?.Position is not { } before || entry.OccupiedCells.Any(cell => !previous.Cells.ContainsKey((cell.X, cell.Y)))) continue;
                if (next.GetPosition(card.Id) is not { } after ||
                    before.X - previous.MainOrigin.X != after.X - next.MainOrigin.X ||
                    before.Y - previous.MainOrigin.Y != after.Y - next.MainOrigin.Y ||
                    previous.GetRotation(card.Id) != next.GetRotation(card.Id) ||
                    next.PlacedCards.Single(entry => entry.CardId == card.Id).OccupiedCells
                        .Any(cell => !next.Cells.ContainsKey((cell.X, cell.Y))))
                    throw new InvalidOperationException($"固定卡 {card.DisplayName} 已落位，无法移动或旋转。");
            }
        }

        /// <summary>选择主功法，原子更新卡牌标记和固定摆放。</summary>
        public void SelectMainGongFa(Npc npc, int cardId, int level, Action<NpcBackpackData>? beforeCommit = null)
        {
            var (cards, layout) = BeginEdit(npc);
            var vitalIds = FindVitalItems(layout, cards);
            if (cards.MainGongFaCardId is int oldId && oldId != cardId)
            {
                layout.PlacedCards.RemoveAll(entry => entry.CardId == oldId);
                cards.Field.Remove(oldId);
            }
            cards.MainGongFaCardId = cardId; cards.MainGongFaLevel = level;
            var cultivation = GetMainDefinition(cards);
            var main = cultivation.GetBackpackDefinition(level);
            var oldPath = layout.Path;
            layout.Path = npc.GetNpcType() == NpcTypes.NpcType.Human ? cultivation.PathType : PracticePath.None;
            RebuildSpace(layout, cards, main, vitalIds);
            cards.Reserve.Remove(cardId);
            if (!cards.Field.Contains(cardId)) cards.Field.Add(cardId);
            var fixedCells = layout.MainCardCells.ToHashSet();
            var anchor = BackpackCoordinates.ToPosition(new(fixedCells.Min(cell => cell.X), fixedCells.Min(cell => cell.Y)));
            var mainCard = RequireCard(cards, cardId);
            NpcSystemCard.ValidateCard(mainCard);
            if (mainCard.IsConsume || !fixedCells.SetEquals(CellsFromPosition(mainCard, anchor, mainOrigin: layout.MainOrigin)))
                throw new InvalidOperationException($"主功法 {mainCard.DisplayName} 形状与固定格冲突或带有消耗次数。");
            SetPosition(layout, mainCard, anchor, BackpackRotation.None);
            if (oldPath != PracticePath.None && layout.Path == PracticePath.None)
                cards.EquippedFaBao.Clear();
            ApplyPlacement(npc, cards, layout, beforeCommit);
            var cultivationSystem = NpcMgr.Instance.CultivationSystem;
            if (oldPath != layout.Path) cultivationSystem.SyncPracticePath(npc, layout.Path);
            cultivationSystem.SelectMainForPracticeIfEmpty(npc, cardId);
        }

        /// <summary>显式摆放持有卡，更新 Field/Reserve 标记；失败不提交任何候选数据。</summary>
        public void PlaceCard(Npc npc, int cardId, BackpackPosition position, Action<NpcBackpackData>? beforeCommit = null,
            BackpackRotation? rotation = null)
        {
            var (cards, layout) = BeginEdit(npc);
            if (cards.MainGongFaCardId == cardId) throw new InvalidOperationException("主功法固定卡不可移动。");
            var card = RequireCard(cards, cardId);
            NpcSystemCard.ValidateCard(card);
            if (layout.Path != PracticePath.None && card.IsZhaoShi &&
                !ResolveEquipment(layout, cards).Contains(card.ParentCardId))
                throw new InvalidOperationException("只能移动已装备法宝提供的招式。");
            cards.Reserve.Remove(cardId);
            if (!cards.Field.Contains(cardId)) cards.Field.Add(cardId);
            var vitalIds = FindVitalItems(layout, cards);
            SetPosition(layout, card, position, rotation);
            if (layout.Path == PracticePath.Hun &&
                card.BaseData.ExpansionCells.Count > 0 && CanBeVitalItem(card.BaseData.Keywords))
            {
                var main = GetMainDefinition(cards).GetBackpackDefinition(cards.MainGongFaLevel);
                RebuildSpace(layout, cards, main, vitalIds, cardId);
            }
            ApplyPlacement(npc, cards, layout, beforeCommit);
        }

        /// <summary>卸下位置，按正常配装规则校验剩余布局。</summary>
        public void RemovePlacement(Npc npc, int cardId, Action<NpcBackpackData>? beforeCommit = null)
        {
            var (cards, layout) = BeginEdit(npc);
            if (layout.Path != PracticePath.None && cards.Field.Contains(cardId) &&
                RequireCard(cards, cardId).IsZhaoShi)
                throw new InvalidOperationException("招式随父装备收回。");
            var vitalIds = FindVitalItems(layout, cards);
            if (cards.Field.Contains(cardId) && layout.GetPosition(cardId).HasValue && RequireCard(cards, cardId).IsFixed)
                throw new InvalidOperationException("固定卡已落位，无法取下。");
            layout.PlacedCards.RemoveAll(entry => entry.CardId == cardId);
            cards.Field.Remove(cardId);
            cards.Reserve.Remove(cardId);
            if (vitalIds.Remove(cardId))
            {
                var main = GetMainDefinition(cards).GetBackpackDefinition(cards.MainGongFaLevel);
                RebuildSpace(layout, cards, main, vitalIds);
            }
            if (layout.Path == PracticePath.None)
            {
                beforeCommit?.Invoke(layout);
                Commit(npc, cards, layout);
            }
            else ApplyPlacement(npc, cards, layout, beforeCommit);
        }

        /// <summary>失去已装配的卡时清空整套配装，等待角色重新选择主功法。</summary>
        internal bool ClearLoadoutIfEquipped(Npc npc, int cardId)
        {
            var layout = GetData(npc.Id);
            var held = NpcMgr.Instance.CardSystem.GetData(npc.Id);
            layout.PendingWounds.Remove(cardId);
            if (held.MainGongFaCardId != cardId && !held.Field.Contains(cardId) && !held.EquippedFaBao.Contains(cardId))
            {
                layout.PlacedCards.RemoveAll(entry => entry.CardId == cardId);
                return false;
            }

            var cards = held.CloneSelection();
            cards.MainGongFaCardId = null;
            cards.MainGongFaLevel = 1;
            cards.Field.Clear();
            cards.Reserve.Clear();
            cards.EquippedFaBao.Clear();
            Commit(npc, cards, new NpcBackpackData { PendingWounds = new(layout.PendingWounds) });
            return true;
        }
    }
}
