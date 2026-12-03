using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>在模板与进战入口诊断完整的背包装配。</summary>
    public static class BackpackValidation
    {
        /// <summary>从全部持有卡检查必带卡是否已选中并完整落位。</summary>
        internal static void EnsureResidents(NpcBackpackData layout, NpcCardData cards, bool allowPendingWounds = false)
        {
            var missing = cards.AllCards.Where(card => (card.HasKeyword("Resident") || layout.PendingWounds.ContainsKey(card.Id)) &&
                (!cards.MainGongFaCardId.HasValue || !cards.Field.Contains(card.Id) || !layout.GetPosition(card.Id).HasValue) &&
                !(allowPendingWounds && layout.PendingWounds.ContainsKey(card.Id)))
                .Select(card => $"{card.DisplayName}（{card.Id}）").ToArray();
            if (missing.Length > 0)
                throw new InvalidOperationException($"常驻卡尚未装配：{string.Join("、", missing)}。");
        }

        // 纯布局计算只使用传入参数，普通装配与独立战斗副本共用同一套规则。
        /// <summary>从已经解析的装配参数恢复空间定义，供世界和战斗共用。</summary>
        public static BackpackLevelDefine GetDefinition(NpcBackpackData data, NpcCardData cards) => new()
        {
            Level = cards.MainGongFaLevel, Width = data.Width, Height = data.Height,
            ValidCells = [.. data.ValidCells], MainCardCells = [.. data.MainCardCells], CellOverrides = data.EquipmentCells.Select(cell => new BackpackCellDefine { X = cell.X, Y = cell.Y, IsEquipCell = true }).ToList()
        };

        /// <summary>校验完整装配；编辑候选允许非主卡暂未放置，战斗入口必须完整。</summary>
        public static BackpackLevelDefine Validate(NpcBackpackData data, NpcCardData cards, bool requireComplete = true)
        {
            var allCards = cards.AllCards;
            if (allCards.Select(card => card.Id).Distinct().Count() != allCards.Count ||
                cards.AllCardIds.Distinct().Count() != cards.AllCardIds.Count ||
                !cards.AllCardIds.ToHashSet().SetEquals(allCards.Select(card => card.Id)))
                throw new InvalidOperationException("持有卡索引重复或不一致。");
            var byId = allCards.ToDictionary(card => card.Id);
            if (cards.MainGongFaCardId is not int mainId || !byId.ContainsKey(mainId))
                throw new InvalidOperationException("背包必须显式选择一张已持有的主功法卡。");
            if (byId[mainId].HasKeyword("Consume"))
                throw new InvalidOperationException("固定主功法不能使用消耗次数。");
            var definition = GetDefinition(data, cards);
            var valid = definition.GetValidCells();
            var field = cards.Field;
            if (field.Distinct().Count() != field.Count || cards.Reserve.Distinct().Count() != cards.Reserve.Count ||
                field.Intersect(cards.Reserve).Any() || field.Concat(cards.Reserve).Any(id => !byId.ContainsKey(id)))
                throw new InvalidOperationException("Field/Reserve 卡牌重复、交叉或未持有。");
            if (!field.Contains(mainId)) throw new InvalidOperationException("主功法必须在 Field 内。");
            foreach (var cardId in field.Concat(cards.Reserve))
                NpcSystemCard.ValidateConsumeSelection(byId[cardId]);
            if (data.PlacedCards.Select(entry => entry.CardId).Distinct().Count() != data.PlacedCards.Count ||
                data.PlacedCards.Any(entry => !field.Contains(entry.CardId)))
                throw new InvalidOperationException("摆放条目重复或不在 Field 内。");
            var placements = NpcSystemBackpack.GetPlacements(data, cards);
            if (!placements.TryGetValue(mainId, out var fixedCells) || !fixedCells.ToHashSet().SetEquals(definition.MainCardCells))
                throw new InvalidOperationException($"主功法 {byId[mainId].DefineId}/{mainId} 位置 {data.GetPosition(mainId)} 与固定格冲突，不能移动或省略。");
            if (requireComplete && !placements.Keys.ToHashSet().SetEquals(field))
                throw new InvalidOperationException("每张 Field 卡必须有且仅有一份摆放，Reserve 卡不能占格。");
            var occupied = new HashSet<BackpackCell>();
            foreach (var (id, cells) in placements)
            {
                var card = byId[id];
                NpcSystemCard.ValidateCard(card);
                if (cells.Count != card.GetSize() || cells.Distinct().Count() != cells.Count)
                    throw new InvalidOperationException($"卡 {id} 占格数量不等于 Size，或存在重复格。");
                if (cells.Any(cell => !valid.Contains(cell)))
                    throw new InvalidOperationException($"卡 {card.DefineId}/{id} 位置 {data.GetPosition(id)} 越出背包有效空间。");
                if (cells.Any(cell => !occupied.Add(cell)))
                    throw new InvalidOperationException($"卡 {card.DefineId}/{id} 位置 {data.GetPosition(id)} 与其他卡重叠。");
            }
            return definition;
        }

        internal static void ValidateCapacity(Npc npc, NpcCardData cards, int capacity)
        {
            int occupied = NpcMgr.Instance.CardSystem.GetFieldSize(cards);
            int spMax = npc.GetSpMax();
            if (spMax > capacity || occupied > spMax)
                throw new InvalidOperationException($"SP 容量错误：上场占格 {occupied}，SP 上限 {spMax}，背包 {capacity}。");
        }

        /// <summary>记录装备定义及其要求携带的招式清单</summary>
        /// <param name="EquipDefineId">装备定义编号</param>
        /// <param name="Forms">装备要求携带的招式定义</param>
        public sealed record EquippedForms(string EquipDefineId, IReadOnlyList<string>? Forms);
        /// <summary>记录实际放置的招式及其父装备绑定</summary>
        /// <param name="EntryId">招式摆放条目编号</param>
        /// <param name="DefineId">招式定义编号</param>
        /// <param name="ParentEntryId">父装备的条目编号</param>
        /// <param name="HasPosition">招式是否有合法的锚点标记</param>
        public sealed record PlacedForm(int EntryId, string DefineId, int? ParentEntryId, bool HasPosition);
        /// <summary>记录一项装备或招式配置问题</summary>
        /// <param name="EntryId">出错条目编号</param>
        /// <param name="Code">机器可读的问题编号</param>
        /// <param name="Message">可显示的问题描述</param>
        public sealed record EquipmentFormIssue(int EntryId, string Code, string Message);

        /// <summary>按装备条目核对自带招式及坐标。条目标识由调用方提供，格子范围和重叠由布局规则检查。</summary>
        public static IEnumerable<EquipmentFormIssue> CheckEquipmentForms(
            IReadOnlyDictionary<int, EquippedForms> equipment, IEnumerable<PlacedForm> forms)
        {
            var remaining = new Dictionary<(int ParentEntryId, string DefineId), int>();
            foreach (var (entryId, item) in equipment)
            {
                if (item.Forms == null)
                {
                    yield return new(entryId, "equip.forms-invalid", $"装备 {item.EquipDefineId}/{entryId} 的招式清单无效。");
                    continue;
                }

                foreach (var defineId in item.Forms)
                {
                    if (string.IsNullOrWhiteSpace(defineId))
                    {
                        yield return new(entryId, "equip.forms-invalid", $"装备 {item.EquipDefineId}/{entryId} 的招式 ID 不能为空。");
                        continue;
                    }

                    var key = (entryId, defineId);
                    remaining[key] = remaining.GetValueOrDefault(key) + 1;
                }
            }

            foreach (var form in forms)
            {
                if (form.ParentEntryId is not int parentId || parentId == form.EntryId ||
                    !equipment.TryGetValue(parentId, out var parent))
                {
                    yield return new(form.EntryId, "form.parent", $"招式 {form.DefineId}/{form.EntryId} 缺少有效的已装备父卡（{form.ParentEntryId}）。");
                    continue;
                }

                var key = (parentId, form.DefineId);
                if (!remaining.TryGetValue(key, out int count))
                    yield return new(form.EntryId, "form.owner", $"装备 {parent.EquipDefineId}/{parentId} 未提供招式 {form.DefineId}/{form.EntryId}。");
                else if (!form.HasPosition)
                    yield return new(form.EntryId, "form.position", $"装备 {parent.EquipDefineId}/{parentId} 的招式 {form.DefineId}/{form.EntryId} 缺少有效的背包坐标。");
                else if (count == 0)
                    yield return new(form.EntryId, "form.extra", $"装备 {parent.EquipDefineId}/{parentId} 的招式 {form.DefineId}/{form.EntryId} 超出清单数量。");
                else
                    remaining[key] = count - 1;
            }

            foreach (var (key, count) in remaining)
                if (count > 0)
                    yield return new(key.ParentEntryId, "equip.form-missing", $"装备 {equipment[key.ParentEntryId].EquipDefineId}/{key.ParentEntryId} 缺少 {count} 张已放置的招式 {key.DefineId}。");
        }

        // 完整的战前装配才要求装备招式齐全。编辑时允许逐张摆放。
        /// <summary>从备战布局提取招式和装备，校验绑定及占格</summary>
        internal static void EnsureEquipmentForms(NpcBackpackData backpack, NpcCardData cards)
        {
            var field = cards.Field.ToHashSet();
            var placed = backpack.PlacedCards.Where(entry => entry.Position is { X: >= 1, Y: >= 1 })
                .Select(entry => entry.CardId).Where(field.Contains).ToHashSet();
            var equipped = new Dictionary<int, EquippedForms>();
            foreach (int id in NpcSystemBackpack.ResolveEquipment(backpack, cards))
            {
                var equip = EquipMgr.Instance?.GetById(id);
                if (equip == null || !cards.AllCardIds.Contains(id))
                    throw new InvalidOperationException($"装备卡 {id} 未持有或没有对应的装备实例。");
                equipped.Add(id, new(equip.DefineId, equip.FormList));
            }

            var forms = cards.AllCards.Where(card => field.Contains(card.Id) &&
                    CardKeywordRoles.RequireMain(card.BaseData.Keywords, card.DefineId) == CardMainKeyword.ZhaoShi)
                .Select(card => new PlacedForm(card.Id, card.DefineId, card.ParentCardId, placed.Contains(card.Id)));
            var errors = CheckEquipmentForms(equipped, forms).Select(issue => issue.Message).ToArray();
            if (errors.Length != 0)
                throw new InvalidOperationException(string.Join("；", errors));
        }
    }
}
