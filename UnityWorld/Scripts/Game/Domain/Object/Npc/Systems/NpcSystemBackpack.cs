using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.World;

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

        /// <summary>根据中心和最终朝向生成排序后的实际占格。</summary>
        public static List<BackpackCell> CellsFromPosition(Card card, BackpackPosition position, BackpackRotation rotation = BackpackRotation.None,
            BackpackCell mainOrigin = default)
        {
            var body = BackpackCoordinates.Rotate(card.BaseData.Shape, card.BaseData.Shape, rotation);
            return BackpackCoordinates.GetCells(position, body, mainOrigin)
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

        private (bool Success, List<string> Issues) ApplyPlacement(Npc npc, NpcCardData cards, NpcBackpackData layout,
            Action<NpcBackpackData>? beforeCommit)
        {
            var fixedCards = CheckFixedCards(cards, GetData(npc.Id), layout);
            if (!fixedCards.Success) return fixedCards;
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
                    return (false, [$"卡 {card.DisplayName} 位置 {layout.GetPosition(id)} 越出背包有效空间。"]);
                if (cells.Any(cell => !occupied.Add(cell)))
                    return (false, [$"卡 {card.DisplayName} 位置 {layout.GetPosition(id)} 与其他卡重叠。"]);
            }

            var ownedIds = cards.AllCardIds.ToHashSet();
            bool committed = false;
            try
            {
                if (layout.Path == PracticePath.Wu)
                {
                    foreach (var id in active.Except(previous))
                    {
                        var equipped = NpcMgr.Instance.CardSystem.EquipFaBao(cards, id, out var forms);
                        if (!equipped.Success) return equipped;
                        foreach (var form in forms)
                        {
                            if (layout.GetPosition(form.Id).HasValue) continue;
                            var validation = NpcSystemCard.ValidateCard(form);
                            if (!validation.Success) return validation;
                            var candidates = BackpackCoordinates.FindPlacements(layout.Cells, form.BaseData.Shape,
                                occupied.Contains, layout.MainOrigin);
                            if (candidates.Select(p => (BackpackPosition?)p).FirstOrDefault() is not { } position)
                                return (false, [$"没有空位摆放招式 {form.DisplayName}。"]);
                            occupied.UnionWith(CellsFromPosition(form, position, mainOrigin: layout.MainOrigin));
                            cards.Reserve.Remove(form.Id);
                            if (!cards.Field.Contains(form.Id)) cards.Field.Add(form.Id);
                            SetPosition(layout, form, position);
                        }
                    }
                }

                beforeCommit?.Invoke(layout);
                committed = CommitLoadout(npc, cards, layout);
                if (!committed) return (false, [$"无法授予道途 PracticePath_{layout.Path}，已保留原配装。"]);
                return (true, []);
            }
            finally
            {
                // 规则拒绝和意外中断都要撤销新招式。原持有卡属于正式背包，不能一起注销。
                if (!committed)
                    foreach (var id in cards.AllCardIds.Except(ownedIds)) CardMgr.Instance.UnregisterCard(id);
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

        // 道途特质读写角色当前持卡。先接入候选数据，授予失败时把两份旧数据一起放回。
        private bool CommitLoadout(Npc npc, NpcCardData cards, NpcBackpackData layout)
        {
            var previous = GetData(npc.Id);
            var held = NpcMgr.Instance.CardSystem.GetWorldData(npc);
            Commit(npc, cards, layout);
            if (previous.Path == layout.Path) return true;
            bool applied = false;
            try
            {
                applied = NpcMgr.Instance.CultivationSystem.SyncPracticePath(npc, layout.Path);
                return applied;
            }
            finally
            {
                if (!applied) Commit(npc, held, previous);
            }
        }

        /// <summary>在候选布局中先还原位，再从各伤口剩余的完整合法落点中抽选。</summary>
        internal static bool PlacePendingWounds(NpcCardData cards, NpcBackpackData layout, Func<int, int> randomIndex)
        {
            if (layout.PendingWounds.Count == 0 || !cards.MainGongFaCardId.HasValue) return false;
            var occupied = GetPlacements(layout, cards).Values.SelectMany(cells => cells).ToHashSet();
            var pending = cards.AllCards.Where(card => layout.PendingWounds.ContainsKey(card.Id)).ToArray();
            IEnumerable<BackpackPosition> Positions(Card card, BackpackPosition? at = null) =>
                BackpackCoordinates.FindPlacements(layout.Cells, card.BaseData.Shape, occupied.Contains, layout.MainOrigin, at: at);
            void Place(Card card, BackpackPosition position)
            {
                occupied.UnionWith(CellsFromPosition(card, position, mainOrigin: layout.MainOrigin));
                layout.PendingWounds.Remove(card.Id);
                cards.Reserve.Remove(card.Id);
                if (!cards.Field.Contains(card.Id)) cards.Field.Add(card.Id);
                // 和找位使用同一初始卡形，行奇偶取自当前主包原点。
                SetPosition(layout, card, position, BackpackRotation.None);
            }

            int before = layout.PendingWounds.Count;
            foreach (var card in pending)
            {
                if (layout.PendingWounds[card.Id] is not { } origin) continue;
                var position = BackpackCoordinates.ToPosition(new(origin.X + layout.MainOrigin.X, origin.Y + layout.MainOrigin.Y));
                if (Positions(card, position).Any()) Place(card, position);
            }
            foreach (var card in pending.Where(card => layout.PendingWounds.ContainsKey(card.Id)))
            {
                var positions = Positions(card).ToArray();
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
            if (WorldMgr.IsSavingOrLoading) return (false, [WorldMgr.SaveBusyMessage]);
            var cardSystem = NpcMgr.Instance.CardSystem;
            var currentCards = cardSystem.GetWorldData(npc);
            splitSources ??= new Dictionary<int, int>();
            if (!currentCards.AllCardIds.ToHashSet().SetEquals(cards.AllCardIds.Except(splitSources.Keys)) ||
                cards.AllCards.Count != cards.AllCardIds.Count || !cards.AllCards.Select(card => card.Id).ToHashSet().SetEquals(cards.AllCardIds) ||
                cards.AllCardIds.Distinct().Count() != cards.AllCardIds.Count)
                return (false, ["角色持有的卡牌已变化，请重新打开功法背包。"]);
            if (splitSources.Any(pair => pair.Key >= 0 || !cards.AllCardIds.Contains(pair.Key) || !currentCards.AllCardIds.Contains(pair.Value)))
                return (false, ["拆分来源或临时卡已变化，请重新拆分。"]);

            if (layout.PlacedCards.Select(entry => entry.CardId).Distinct().Count() != layout.PlacedCards.Count)
                return (false, ["同一张卡出现多条摆放记录。"]);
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
                        !card.GetKeywords().SequenceEqual(source.GetKeywords()) || !card.BaseData.MatchesStackDefinition(source.BaseData)))
                    return (false, [$"物品 {source.DisplayName} 的份数或状态已变化，请重新拆分。"]);
                sourceStacks.Add((source, remaining.GetStack()));
            }

            // 草稿独立持有基础数据和关键词，待保存通过才分配正式编号。
            var forms = new List<DraftFormCard>();
            var usedIds = cards.AllCardIds.ToHashSet();
            foreach (var (id, parentId, defineId) in newForms)
            {
                var define = CardDefineMgr.Instance.Get(defineId);
                if (define?.Keywords?.Contains("ZhaoShi") != true || !usedIds.Add(id) ||
                    !cards.Field.Contains(id) || !layout.GetPosition(id).HasValue)
                    return (false, [$"招式 {defineId}/{id} 无效或未摆放。"]);
                var form = new DraftFormCard(id, parentId, define);
                forms.Add(form);
                cardSystem.GainCard(cards, form);
            }
            var validation = ValidationMgr.Instance!;
            // 卡牌、中心和朝向通过校验后才能按本命物重算空间。
            var result = validation.Validate("保存配装",
                () => CheckFixedCards(cards, GetData(npc.Id), layout),
                () => validation.Backpack.ValidateLoadout(npc, layout, cards, allowEmpty: true, replenishWounds: replenishWounds));
            if (!result.Success) return result;
            if (cards.MainGongFaCardId.HasValue && !MatchesSpace(npc, layout, cards))
                return (false, ["配装草稿的空间与主功法和本命物不符。"]);

            if (replenishWounds && !PlacePendingWounds(cards, layout, count => npc.Soul.Random(0, count)))
                return (false, ["背包暂时没有可用于补入伤势的合法落点。"]);

            var created = new List<int>();
            bool committed = false;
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
                committed = CommitLoadout(npc, cards, layout);
                if (!committed) return (false, [$"无法授予道途 PracticePath_{layout.Path}，已保留原配装。"]);
                foreach (var (source, remaining) in sourceStacks) source.BaseData.Stack = remaining;
            }
            finally
            {
                if (!committed)
                    foreach (int id in created) CardMgr.Instance.UnregisterCard(id);
            }
            return (true, []);
        }

        private sealed class DraftFormCard : Card
        {
            public CardDefine Definition { get; }
            public override CardBaseData BaseData { get; }
            public override CardKeywordData KeywordData { get; }

            public DraftFormCard(int id, int parentId, CardDefine definition)
            {
                Id = id; ParentCardId = parentId; DefineId = definition.ID; DisplayName = definition.DisplayName;
                Definition = definition;
                BaseData = CardMgr.CreateBaseData(definition);
                KeywordData = CardMgr.Instance.KeywordSystem.CreateData(definition);
            }
        }

        // 仅在确认卡牌已持有后取实例。内部索引不一致时保留原始报错。
        private static Card RequireCard(NpcCardData cards, int cardId) => cards.AllCards.Single(card => card.Id == cardId);

        internal static CultivationDefine? GetMainDefinition(NpcCardData cards)
        {
            if (cards.MainGongFaCardId is not int mainId) return null;
            var card = cards.AllCards.SingleOrDefault(held => held.Id == mainId);
            var gongFa = GongFaMgr.Instance.GetById(mainId);
            return card != null && gongFa?.DefineId == card.DefineId ? CultivationDefineMgr.Instance.Get(card.DefineId) : null;
        }

        // 主功法定原包。各本命物独立与原包接合，扩展交叠后的格子只算一次。
        /// <summary>计算与原主包共边的本命物本体和包外扩展格。</summary>
        public static (List<BackpackCell> Body, List<BackpackCell> Expansion)? JoinVitalItem(
            BackpackLevelDefine main, BackpackCell origin, BackpackPosition position,
            IReadOnlyList<BackpackCell> bodyShape, IReadOnlyList<BackpackCell> expansionShape)
        {
            bool InMain(int x, int y) => main.ValidCells.Contains(new(x - origin.X, y - origin.Y));
            var expansion = BackpackCoordinates.GetCells(position, expansionShape, origin)
                .Where(cell => !InMain(cell.X, cell.Y)).ToList();
            if (expansion.Count == 0) return null;
            var body = BackpackCoordinates.GetCells(position, bodyShape, origin);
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
            layout.Center = Normalize(FromMain(main.Center));
            return new(checked(-minX), checked(-minY));
        }

        /// <summary>判断卡牌类型能否作为本命物。</summary>
        public static bool CanBeVitalItem(IEnumerable<string> keywords)
            // 符箓结算后必须能召回，本命物会锁定占格。
            => !keywords.Any(keyword => keyword is "Consume" or "Temp" or "ZhaoShi" or "Wound" or "FuLu");

        /// <summary>按占格的本命标记识别卡牌。扩展格上的普通卡不带本命标记。</summary>
        public static bool IsVitalCard(NpcBackpackData layout, IReadOnlyList<BackpackCell> cells)
            => cells.Count > 0 && cells.All(cell => layout.Cells.TryGetValue((cell.X, cell.Y), out var tile) && tile.IsVitalCard);

        private static (bool Success, List<string> Issues) RebuildSpace(NpcBackpackData layout, NpcCardData cards, BackpackLevelDefine main,
            IReadOnlySet<int> vitalIds, int? editedCardId = null, HashSet<int>? displaced = null)
        {
            var attachments = new List<(List<BackpackCell> Body, List<BackpackCell> Expansion)>();
            if (layout.Path == PracticePath.Hun)
            {
                foreach (var entry in layout.PlacedCards)
                {
                    if ((!vitalIds.Contains(entry.CardId) && entry.CardId != editedCardId) ||
                        entry.CardId == cards.MainGongFaCardId || entry.Position is not { } position) continue;
                    var card = RequireCard(cards, entry.CardId);
                    if (card.BaseData.ExpansionCells.Count == 0 || !CanBeVitalItem(card.GetKeywords())) continue;
                    var body = card.BaseData.Shape;
                    var attachment = JoinVitalItem(main, layout.MainOrigin, position,
                        BackpackCoordinates.Rotate(body, body, entry.Rotation),
                        BackpackCoordinates.Rotate(body, card.BaseData.ExpansionCells, entry.Rotation));
                    if (attachment.HasValue) attachments.Add(attachment.Value);
                    else if (displaced != null) displaced.Add(entry.CardId);
                    else if (entry.CardId != editedCardId)
                        return (false, [$"本命物 {card.DisplayName} 无法与原主包共边。"]);
                }
            }
            var shift = ComposeSpace(layout, main, attachments);
            if (shift != default)
                foreach (var entry in layout.PlacedCards)
                    if (entry.Position is { } position)
                        SetPosition(layout, RequireCard(cards, entry.CardId),
                            new(checked(position.X + shift.X), checked(position.Y + shift.Y)), entry.Rotation);
            return (true, []);
        }

        private static HashSet<int> FindVitalItems(NpcBackpackData layout, NpcCardData cards)
            => layout.Path == PracticePath.Hun && layout.Cells.Values.Any(cell => cell.IsVitalCard)
                ? GetPlacements(layout, cards).Where(entry => IsVitalCard(layout, entry.Value)).Select(entry => entry.Key).ToHashSet()
                : [];

        // 玩家可以编辑摆放，不能改写主功法、本命物或装备格提供的空间。
        internal static bool MatchesSpace(Npc npc, NpcBackpackData layout, NpcCardData cards)
        {
            var method = GetMainDefinition(cards)!;
            var expected = layout.Clone();
            expected.Path = npc.GetNpcType() == NpcTypes.NpcType.Human ? method.PathType : PracticePath.None;
            if (!RebuildSpace(expected, cards, method.GetBackpackDefinition(cards.MainGongFaLevel), FindVitalItems(layout, cards)).Success)
                return false;
            return expected.Path == layout.Path && expected.Center == layout.Center && expected.MainOrigin == layout.MainOrigin &&
                expected.Width == layout.Width && expected.Height == layout.Height && expected.Cells.Count == layout.Cells.Count &&
                expected.Cells.All(pair => layout.Cells.TryGetValue(pair.Key, out var cell) && cell == pair.Value &&
                    cell.IsMainCard == pair.Value.IsMainCard && cell.IsEquipCell == pair.Value.IsEquipCell &&
                    cell.IsVitalCard == pair.Value.IsVitalCard && cell.IsExpansionCell == pair.Value.IsExpansionCell);
        }

        /// <summary>一起更新候选布局中的中心、朝向和实际占格。</summary>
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
        public static (bool Success, List<string> Issues) CheckFixedCards(NpcCardData cards, NpcBackpackData previous, NpcBackpackData next)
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
                    return (false, [$"固定卡 {card.DisplayName} 已落位，无法移动或旋转。"]);
            }
            return (true, []);
        }

        internal static bool HasLevel(CultivationDefine method, int level) =>
            level == 1 || level > 1 && method.BackpackLevels.Any(layout => layout.Level == level);

        /// <summary>选择主功法，原子更新卡牌标记和固定摆放。</summary>
        public (bool Success, List<string> Issues) SelectMainGongFa(Npc npc, int cardId, int level, Action<NpcBackpackData>? beforeCommit = null)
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
            if (cultivation == null || !HasLevel(cultivation, level))
                return (false, [$"主功法 {cardId} 没有有效的功法绑定或等级 {level} 布局。"]);
            var main = cultivation.GetBackpackDefinition(level);
            var oldPath = layout.Path;
            layout.Path = npc.GetNpcType() == NpcTypes.NpcType.Human ? cultivation.PathType : PracticePath.None;
            var space = RebuildSpace(layout, cards, main, vitalIds);
            if (!space.Success) return space;
            cards.Reserve.Remove(cardId);
            if (!cards.Field.Contains(cardId)) cards.Field.Add(cardId);
            var fixedCells = layout.MainCardCells.ToHashSet();
            var anchor = BackpackCoordinates.ToPosition(layout.Center);
            var mainCard = RequireCard(cards, cardId);
            var validation = NpcSystemCard.ValidateCard(mainCard);
            if (!validation.Success) return validation;
            if (mainCard.IsConsume || !fixedCells.SetEquals(CellsFromPosition(mainCard, anchor, mainOrigin: layout.MainOrigin)))
                return (false, [$"主功法 {mainCard.DisplayName} 形状与固定格冲突或带有消耗次数。"]);
            SetPosition(layout, mainCard, anchor, BackpackRotation.None);
            if (oldPath != PracticePath.None && layout.Path == PracticePath.None)
                cards.EquippedFaBao.Clear();
            return ApplyPlacement(npc, cards, layout, beforeCommit);
        }

        /// <summary>显式摆放持有卡，更新 Field/Reserve 标记；失败不提交任何候选数据。</summary>
        public (bool Success, List<string> Issues) PlaceCard(Npc npc, int cardId, BackpackPosition position, Action<NpcBackpackData>? beforeCommit = null,
            BackpackRotation? rotation = null)
        {
            var (cards, layout) = BeginEdit(npc);
            if (cards.MainGongFaCardId == cardId) return (false, ["主功法固定卡不可移动。"]);
            var card = cards.AllCards.SingleOrDefault(held => held.Id == cardId);
            if (card == null) return (false, [$"未持有卡 {cardId}。"]);
            if (position.X == int.MinValue || position.Y == int.MinValue || rotation.HasValue && !Enum.IsDefined(rotation.Value))
                return (false, ["卡牌中心或朝向无效。"]);
            var validation = NpcSystemCard.ValidateCard(card);
            if (!validation.Success) return validation;
            if (layout.Path != PracticePath.None && card.IsZhaoShi &&
                !ResolveEquipment(layout, cards).Contains(card.ParentCardId))
                return (false, ["只能移动已装备法宝提供的招式。"]);
            cards.Reserve.Remove(cardId);
            if (!cards.Field.Contains(cardId)) cards.Field.Add(cardId);
            var vitalIds = FindVitalItems(layout, cards);
            SetPosition(layout, card, position, rotation);
            if (layout.Path == PracticePath.Hun &&
                card.BaseData.ExpansionCells.Count > 0 && CanBeVitalItem(card.GetKeywords()))
            {
                var method = GetMainDefinition(cards);
                if (method == null) return (false, ["请先选择有效的主功法。"]);
                var space = RebuildSpace(layout, cards, method.GetBackpackDefinition(cards.MainGongFaLevel), vitalIds, cardId);
                if (!space.Success) return space;
            }
            return ApplyPlacement(npc, cards, layout, beforeCommit);
        }

        /// <summary>卸下位置，按正常配装规则校验剩余布局。</summary>
        public (bool Success, List<string> Issues) RemovePlacement(Npc npc, int cardId, Action<NpcBackpackData>? beforeCommit = null)
        {
            var (cards, layout) = BeginEdit(npc);
            if (cards.MainGongFaCardId == cardId) return (false, ["不能卸下或候补当前主功法，请先显式选择另一主功法。"]);
            var card = cards.AllCards.SingleOrDefault(held => held.Id == cardId);
            if (card == null) return (false, [$"未持有卡 {cardId}。"]);
            if (layout.Path != PracticePath.None && cards.Field.Contains(cardId) && card.IsZhaoShi)
                return (false, ["招式随父装备收回。"]);
            var vitalIds = FindVitalItems(layout, cards);
            if (cards.Field.Contains(cardId) && layout.GetPosition(cardId).HasValue && card.IsFixed)
                return (false, ["固定卡已落位，无法取下。"]);
            layout.PlacedCards.RemoveAll(entry => entry.CardId == cardId);
            cards.Field.Remove(cardId);
            cards.Reserve.Remove(cardId);
            if (vitalIds.Remove(cardId))
            {
                var method = GetMainDefinition(cards);
                if (method == null) return (false, ["请先选择有效的主功法。"]);
                var space = RebuildSpace(layout, cards, method.GetBackpackDefinition(cards.MainGongFaLevel), vitalIds);
                if (!space.Success) return space;
            }
            if (layout.Path != PracticePath.None) return ApplyPlacement(npc, cards, layout, beforeCommit);
            beforeCommit?.Invoke(layout);
            Commit(npc, cards, layout);
            return (true, []);
        }

        // 持卡消失不能像手动卸装那样拒绝操作。仅收回失去依赖的摆放，其余卡不动。
        internal NpcCardData DetachLostCards(Npc npc, NpcCardData held, Card lost, HashSet<int> removed)
        {
            var current = GetData(npc.Id);
            if (held.MainGongFaCardId != lost.Id && !held.Field.Any(removed.Contains) &&
                !held.EquippedFaBao.Any(removed.Contains))
            {
                held.Reserve.RemoveAll(removed.Contains);
                current.PlacedCards.RemoveAll(entry => removed.Contains(entry.CardId));
                foreach (int id in removed) current.PendingWounds.Remove(id);
                return held;
            }

            var cards = held.CloneSelection();
            var layout = current.Clone();
            foreach (int id in removed) layout.PendingWounds.Remove(id);
            if (cards.MainGongFaCardId == lost.Id)
            {
                cards.MainGongFaCardId = null;
                cards.MainGongFaLevel = 1;
                cards.Field.Clear();
                cards.Reserve.Clear();
                cards.EquippedFaBao.Clear();
                foreach (var wound in cards.AllCards.Where(c => c.IsWound && !removed.Contains(c.Id)))
                    layout.PendingWounds.TryAdd(wound.Id, null);
                Commit(npc, cards, new NpcBackpackData { PendingWounds = layout.PendingWounds });
                return cards;
            }

            var detached = new HashSet<int>(removed);
            // 单独失去上场招式时，父装备不再具备整套招式。收回装配，保留装备及其余招式实例。
            if (lost.IsZhaoShi && lost.ParentCardId != lost.Id && cards.Field.Contains(lost.Id))
            {
                detached.Add(lost.ParentCardId);
                foreach (var form in cards.AllCards.Where(c => c.IsZhaoShi && c.ParentCardId == lost.ParentCardId))
                    detached.Add(form.Id);
            }

            var vitalIds = FindVitalItems(layout, cards);
            if (vitalIds.Remove(lost.Id))
                ShrinkAfterVitalLoss(layout, cards, vitalIds, detached);

            layout.PlacedCards.RemoveAll(entry => detached.Contains(entry.CardId));
            cards.Field.RemoveAll(detached.Contains);
            cards.Reserve.RemoveAll(detached.Contains);
            cards.EquippedFaBao.RemoveAll(detached.Contains);
            PlacePendingWounds(cards, layout, count => npc.Soul.Random(0, count));
            Commit(npc, cards, layout);
            return cards;
        }

        private static void ShrinkAfterVitalLoss(NpcBackpackData layout, NpcCardData cards,
            HashSet<int> vitalIds, HashSet<int> detached)
        {
            var main = GetMainDefinition(cards)!.GetBackpackDefinition(cards.MainGongFaLevel);
            RebuildSpace(layout, cards, main, vitalIds, displaced: detached);
            var valid = layout.ValidCells.ToHashSet();
            foreach (var entry in layout.PlacedCards)
            {
                if (detached.Contains(entry.CardId) || entry.Position is not { } position) continue;
                if (cards.Reserve.Contains(entry.CardId))
                {
                    if (!ValidationMgr.Instance!.Backpack.ValidatePreparationPlacement(valid, entry.OccupiedCells, layout.MainOrigin).Success)
                        detached.Add(entry.CardId);
                    continue;
                }
                if (entry.OccupiedCells.All(valid.Contains)) continue;
                detached.Add(entry.CardId);
                if (!RequireCard(cards, entry.CardId).IsWound) continue;
                var center = BackpackCoordinates.ToCell(position);
                layout.PendingWounds[entry.CardId] = new(center.X - layout.MainOrigin.X, center.Y - layout.MainOrigin.Y);
            }
        }
    }
}
