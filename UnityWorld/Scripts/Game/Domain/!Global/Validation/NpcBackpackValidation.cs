using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>按背包装配和占格规则收集校验问题。</summary>
    public sealed class NpcBackpackValidation
    {
        /// <summary>校验角色的完整配装。保存可以允许空配装和等待回填的伤势。</summary>
        public (bool Success, List<string> Issues) ValidateLoadout(Npc npc, NpcBackpackData layout, NpcCardData cards,
            bool allowEmpty = false, bool replenishWounds = false)
        {
            if (layout.PlacedCards.Select(entry => entry.CardId).Distinct().Count() != layout.PlacedCards.Count)
                return (false, ["同一张卡出现多条摆放记录。"]);
            var issues = new List<string>();
            // 只限制战前配装。局内召回写入本场的候补，不改变角色已装备的功法。
            if (cards.Reserve.Any(id => GongFaMgr.Instance.GetById(id) != null))
                issues.Add("功法不能放入备战区。");
            var missing = cards.AllCards.Where(card => (card.IsResident || layout.PendingWounds.ContainsKey(card.Id)) &&
                (!cards.MainGongFaCardId.HasValue || !cards.Field.Contains(card.Id) || !layout.GetPosition(card.Id).HasValue) &&
                !(replenishWounds && layout.PendingWounds.ContainsKey(card.Id)))
                .Select(card => $"{card.DisplayName}（{card.Id}）").ToArray();
            if (missing.Length > 0) issues.Add($"常驻卡尚未装配：{string.Join("、", missing)}。");

            if (allowEmpty && !cards.MainGongFaCardId.HasValue)
            {
                if (cards.Field.Count != 0 || layout.PlacedCards.Count != 0)
                    issues.Add("请先将功法放入丹田。");
                return (issues.Count == 0, issues);
            }

            if (cards.MainGongFaCardId is int mainId && cards.AllCards.Count(card => card.Id == mainId) == 1 &&
                (NpcSystemBackpack.GetMainDefinition(cards) is not { } method || !NpcSystemBackpack.HasLevel(method, cards.MainGongFaLevel)))
                issues.Add($"主功法 {mainId} 没有有效绑定或对应等级的布局。");
            var placement = ValidatePlacements(layout, cards);
            issues.AddRange(placement.Issues);
            if (placement.Success)
            {
                var equipment = new Dictionary<int, EquippedForms>();
                foreach (int id in NpcSystemBackpack.ResolveEquipment(layout, cards))
                {
                    var equip = EquipMgr.Instance?.GetById(id);
                    if (equip == null || !cards.AllCardIds.Contains(id))
                        issues.Add($"装备卡 {id} 未持有或没有对应的装备实例。");
                    else
                        equipment.Add(id, new(equip.DefineId, equip.FormList));
                }

                // 场上校验通过后，每张上场招式已有合法占格。
                var forms = cards.AllCards.Where(card => card.IsZhaoShi && cards.Field.Contains(card.Id))
                    .Select(card => new PlacedForm(card.Id, card.DefineId, card.ParentCardId, HasPosition: true));
                issues.AddRange(ValidateEquipmentForms(equipment, forms, out _).Issues);
            }
            if (!replenishWounds && cards.MainGongFaCardId.HasValue)
            {
                int usedSp = NpcMgr.Instance.CardSystem.GetFieldSize(cards);
                int spMax = npc.GetSpMax();
                if (usedSp > spMax || spMax > layout.Cells.Count)
                    issues.Add($"SP 容量错误：上场占格 {usedSp}，SP 上限 {spMax}，背包 {layout.Cells.Count}。");
            }
            return (issues.Count == 0, issues);
        }

        /// <summary>备战卡须整张在合成盘以外，任一格沿六向贴边即可。</summary>
        public (bool Success, List<string> Issues) ValidatePreparationPlacement(IReadOnlySet<BackpackCell> field,
            IEnumerable<BackpackCell> cells, BackpackCell mainOrigin = default)
        {
            bool touches = false;
            foreach (var cell in cells)
            {
                if (field.Contains(cell)) return (false, ["备战卡须整张位于背包外。"]);
                for (int i = 0; i < 6 && !touches; i++)
                    touches = field.Contains(BackpackCoordinates.Neighbor(cell, i, mainOrigin));
            }
            return touches ? (true, []) : (false, ["备战卡须至少有一格与背包共边。"]);
        }

        /// <summary>核对选卡分组及整套摆放，上场占包内，备战在包外共边。</summary>
        internal (bool Success, List<string> Issues) ValidatePlacements(NpcBackpackData data, NpcCardData cards)
        {
            var issues = new List<string>();
            var byId = new Dictionary<int, Card>();
            foreach (var card in cards.AllCards) byId.TryAdd(card.Id, card);
            var ids = cards.AllCardIds.ToHashSet();
            if (byId.Count != cards.AllCards.Count || ids.Count != cards.AllCardIds.Count || !ids.SetEquals(byId.Keys))
                issues.Add("持有卡索引重复或不一致。");
            var main = cards.MainGongFaCardId is int mainId ? byId.GetValueOrDefault(mainId) : null;
            if (main == null) return (false, [.. issues, "背包必须显式选择一张已持有的主功法卡。"]);
            else if (main.IsConsume) issues.Add("固定主功法不能使用消耗次数。");
            var definition = data.ToLevelDefinition(cards.MainGongFaLevel);
            var valid = definition.GetValidCells();

            var field = cards.Field.ToHashSet();
            var reserve = cards.Reserve.ToHashSet();
            if (field.Count != cards.Field.Count || reserve.Count != cards.Reserve.Count ||
                field.Overlaps(reserve) || field.Concat(reserve).Any(id => !byId.ContainsKey(id)))
                issues.Add("Field/Reserve 卡牌重复、交叉或未持有。");
            if (main != null && !field.Contains(main.Id)) issues.Add("主功法必须在 Field 内。");
            foreach (int id in field.Union(reserve))
            {
                if (!byId.TryGetValue(id, out var card)) continue;
                if (reserve.Contains(id) && card.IsZhaoShi) issues.Add($"招式 {card.DisplayName}/{id} 不能备战。");
                issues.AddRange(NpcSystemCard.ValidateCard(card).Issues);
            }

            var occupied = new HashSet<BackpackCell>();
            var entries = new HashSet<int>();
            var placed = new HashSet<int>();
            foreach (var entry in data.PlacedCards)
            {
                bool isField = field.Contains(entry.CardId);
                if (!entries.Add(entry.CardId) || (!isField && !reserve.Contains(entry.CardId)))
                {
                    issues.Add($"卡 {entry.CardId} 的摆放重复或未列入出战、备战卡组。");
                    continue;
                }
                if (entry.Position is not { } position || !byId.TryGetValue(entry.CardId, out var card)) continue;
                if (isField) placed.Add(card.Id);
                // 备战区允许负坐标。只有无法转成内部坐标的中心、空形状和非法朝向不能展开。
                if (position.X == int.MinValue || position.Y == int.MinValue || !Enum.IsDefined(entry.Rotation) ||
                    card.BaseData.Shape is not { Count: > 0 })
                {
                    issues.Add($"卡 {card.DefineId}/{card.Id} 的中心或朝向无效。");
                    continue;
                }
                var cells = NpcSystemBackpack.CellsFromPosition(card, position, entry.Rotation, data.MainOrigin);
                if (!cells.SequenceEqual(entry.OccupiedCells))
                    issues.Add($"卡 {card.DefineId}/{card.Id} 的占格与中心或朝向不一致。");
                if (card.Id == main?.Id && (entry.Rotation != BackpackRotation.None ||
                    position != BackpackCoordinates.ToPosition(data.Center) || !cells.ToHashSet().SetEquals(definition.MainCardCells)))
                    issues.Add($"主功法 {card.DefineId}/{card.Id} 位置 {position} 与固定格冲突，不能移动。");
                if (!isField)
                    foreach (string issue in ValidatePreparationPlacement(valid, cells, data.MainOrigin).Issues)
                        issues.Add($"卡 {card.DisplayName}/{card.Id} 备战位置 {position}：{issue}");
                if (isField && cells.Any(cell => !valid.Contains(cell)))
                    issues.Add($"卡 {card.DefineId}/{card.Id} 位置 {position} 越出背包有效空间。");
                if (occupied.Overlaps(cells))
                    issues.Add($"卡 {card.DefineId}/{card.Id} 位置 {position} 与其他卡重叠。");
                occupied.UnionWith(cells);
            }
            if (main != null && !placed.Contains(main.Id)) issues.Add("主功法必须完整落在固定格。");
            if (!placed.SetEquals(field)) issues.Add("每张出战卡都必须有摆放位置。");
            return (issues.Count == 0, issues);
        }

        /// <summary>记录装备定义及其要求携带的招式清单</summary>
        /// <param name="EquipDefineId">装备定义编号</param>
        /// <param name="Forms">装备要求携带的招式定义</param>
        public sealed record EquippedForms(string EquipDefineId, IReadOnlyList<string>? Forms);
        /// <summary>记录实际放置的招式及其父装备绑定</summary>
        /// <param name="EntryId">招式摆放条目编号</param>
        /// <param name="DefineId">招式定义编号</param>
        /// <param name="ParentEntryId">父装备的条目编号</param>
        /// <param name="HasPosition">招式是否有合法的中心标记</param>
        public sealed record PlacedForm(int EntryId, string DefineId, int? ParentEntryId, bool HasPosition);
        /// <summary>记录一项装备或招式配置问题</summary>
        /// <param name="EntryId">出错条目编号</param>
        /// <param name="Code">机器可读的问题编号</param>
        /// <param name="Message">可显示的问题描述</param>
        public sealed record EquipmentFormIssue(int EntryId, string Code, string Message);

        /// <summary>按装备条目核对自带招式及坐标。条目标识由调用方提供，格子范围和重叠由布局规则检查。</summary>
        public (bool Success, List<string> Issues) ValidateEquipmentForms(
            IReadOnlyDictionary<int, EquippedForms> equipment, IEnumerable<PlacedForm> forms, out List<EquipmentFormIssue> details)
        {
            details = [];
            var remaining = new Dictionary<(int ParentEntryId, string DefineId), int>();
            foreach (var (entryId, item) in equipment)
            {
                if (item.Forms == null)
                {
                    details.Add(new(entryId, "equip.forms-invalid", $"装备 {item.EquipDefineId}/{entryId} 的招式清单无效。"));
                    continue;
                }

                foreach (var defineId in item.Forms)
                {
                    if (string.IsNullOrWhiteSpace(defineId))
                    {
                        details.Add(new(entryId, "equip.forms-invalid", $"装备 {item.EquipDefineId}/{entryId} 的招式 ID 不能为空。"));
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
                    details.Add(new(form.EntryId, "form.parent", $"招式 {form.DefineId}/{form.EntryId} 缺少有效的已装备父卡（{form.ParentEntryId}）。"));
                    continue;
                }

                var key = (parentId, form.DefineId);
                if (!remaining.TryGetValue(key, out int count))
                    details.Add(new(form.EntryId, "form.owner", $"装备 {parent.EquipDefineId}/{parentId} 未提供招式 {form.DefineId}/{form.EntryId}。"));
                else if (!form.HasPosition)
                    details.Add(new(form.EntryId, "form.position", $"装备 {parent.EquipDefineId}/{parentId} 的招式 {form.DefineId}/{form.EntryId} 缺少有效的背包坐标。"));
                else if (count == 0)
                    details.Add(new(form.EntryId, "form.extra", $"装备 {parent.EquipDefineId}/{parentId} 的招式 {form.DefineId}/{form.EntryId} 超出清单数量。"));
                else
                    remaining[key] = count - 1;
            }

            foreach (var (key, count) in remaining)
                if (count > 0)
                    details.Add(new(key.ParentEntryId, "equip.form-missing", $"装备 {equipment[key.ParentEntryId].EquipDefineId}/{key.ParentEntryId} 缺少 {count} 张已放置的招式 {key.DefineId}。"));
            return (details.Count == 0, details.Select(issue => issue.Message).ToList());
        }

    }
}
