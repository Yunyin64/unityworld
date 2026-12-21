using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public sealed partial class TcaEffectMgr
    {
        /// <summary>当前费用目录。一次枚举须持有同一个目录。</summary>
        public TcaCostCatalog Costs => CurrentCatalog().Costs;

        /// <summary>按本体占格查询形状，未指定格数时返回所有合法形状。</summary>
        public IReadOnlyList<ShapeDefine> GetShapes(int? size = null)
        {
            var shapes = CurrentCatalog().Shapes;
            return shapes.Values.Where(shape => new CardDefine { SizeShape = shape.ID }.GetSize(shapes.GetValueOrDefault)
                is int count && (size == null || size == count)).OrderBy(shape => shape.ID, StringComparer.Ordinal).ToArray();
        }

        /// <summary>分开显示空间分与费用修正。只按本次选定的配表规则限制费用总数。</summary>
        public (double Space, double Adjustment, double Total) CalculateBudget(CardDefine card,
            IReadOnlyCollection<int>? totals = null, bool equal = false)
        {
            return CalculateBudget(CurrentCatalog(), card, totals, equal);
        }

        private static (double Space, double Adjustment, double Total) CalculateBudget(CatalogSnapshot snapshot, CardDefine card,
            IReadOnlyCollection<int>? totals, bool equal)
        {
            int size = card.GetSize(snapshot.Shapes.GetValueOrDefault)
                ?? throw new InvalidDataException($"形状 {card.SizeShape} 缺失或不合法。");
            var shape = snapshot.Shapes[card.SizeShape];
            if (shape.Score is not double space || !double.IsFinite(space))
                throw new InvalidDataException($"形状 {shape.ID} 缺少有效 Score。");
            var cost = TcaCost.FromManaCost(card.ManaCost);
            if (card.Keywords.Contains("Passive"))
            {
                if (cost != default) throw new InvalidDataException("常驻被动应使用空费用。");
                return (space, 0, space);
            }
            if (cost == default) throw new InvalidDataException("主动卡至少需要一份费用。");
            int total = snapshot.Costs.Find(cost).Total;
            if ((equal && size != total) || (totals != null && !totals.Contains(total)))
                throw new InvalidDataException($"{size} 格 {total} 费不在本次配表范围。");
            double adjustment = snapshot.Costs.GetScore(cost);
            return (space, adjustment, space + adjustment);
        }

        /// <summary>锁定一个基础端口及已填实参，对每个成本独立选择最贴近预算的合法档位。</summary>
        public IReadOnlyList<(string ShapeId, TcaCost Cost, double? Budget, TcaEffectResult? Result, string Error)> DrawVariants(
            TcaSlot locked, IEnumerable<string> shapes, IEnumerable<TcaCost> costs, bool equal = false)
        {
            var snapshot = CurrentCatalog();
            var mode = locked.Kind switch
            {
                APIType.Action => TcaMode.Action,
                APIType.Contest => TcaMode.Contest,
                APIType.Aura => TcaMode.Aura,
                _ => throw new InvalidDataException("批量制卡需要选择动作、拼点或光环。")
            };
            var template = CreateTemplate(mode, null);
            var entry = Candidates(snapshot.Slots, template.Effects[0], 0).FirstOrDefault(e => e.Id == locked.TemplateId)
                ?? throw new InvalidDataException($"素材 {locked.TemplateId} 无法单独作为基础效果。");
            var options = Completions(entry, null, locked, false)
                .Select(slot => (Slot: slot, Score: NodeScore(slot, entry)!.Value * entry.Multiplier))
                .OrderByDescending(item => item.Score).ToArray();
            if (options.Length == 0) throw new InvalidDataException("锁定参数没有相容档位。");
            var results = new List<(string, TcaCost, double?, TcaEffectResult?, string)>();
            var fees = costs.Distinct().ToArray();
            foreach (string shape in shapes.Distinct())
            foreach (var fee in fees)
            {
                try
                {
                    var card = new CardDefine { SizeShape = shape, ManaCost = fee.ToManaCost(),
                        Keywords = [mode == TcaMode.Aura ? "Passive" : "Active"] };
                    if (equal && mode != TcaMode.Aura && card.GetSize(snapshot.Shapes.GetValueOrDefault) is int size && size != card.ManaCost.Values.Sum()) continue;
                    var budget = CalculateBudget(snapshot, card, null, equal).Total;
                    var choice = options.FirstOrDefault(item => item.Score <= budget);
                    if (choice.Slot == null)
                    {
                        results.Add((shape, fee, budget, null, $"最低 {options[^1].Score:0.##} 分，还缺 {options[^1].Score - budget:0.##} 分。"));
                        continue;
                    }
                    template.Effects[0].Slots[0] = choice.Slot;
                    var result = Evaluate(snapshot, template.Copy());
                    if (!(result.Score <= budget)) throw new InvalidDataException("档位未通过预算复核。");
                    results.Add((shape, fee, budget, result, ""));
                }
                catch (InvalidDataException error) { results.Add((shape, fee, null, null, error.Message)); }
            }
            return results;
        }

        private static ShapeDefine DrawShape(IEnumerable<ShapeDefine> shapes, Rng rng)
        {
            if (!TryPickWeighted(shapes.OrderBy(s => s.ID, StringComparer.Ordinal), s => s.Weight, rng, out var shape))
                throw new InvalidDataException("形状没有符合规格且可配费用的正权重候选。");
            return shape;
        }

        /// <summary>按形状、费用行、配色顺序抽取。固定项不消耗随机数，失败不写入草稿。</summary>
        public (string ShapeId, TcaCost Cost) DrawCost(Rng rng, int? size = null, IReadOnlyCollection<int>? totals = null,
            bool equal = false, bool passive = false, string? fixedShape = null, TcaCost? fixedCost = null)
        {
            var snapshot = CurrentCatalog();
            var costs = snapshot.Costs;
            if (passive && fixedCost.HasValue && fixedCost.Value != default)
                throw new InvalidDataException("常驻被动应使用空费用。");
            if (!passive && fixedCost.HasValue && fixedCost.Value == default)
                throw new InvalidDataException("主动卡至少需要一份费用。");
            if (!passive && fixedCost.HasValue) costs.GetScore(fixedCost.Value);
            var rows = costs.Patterns.Where(row => row.Score.HasValue && (totals == null || totals.Contains(row.Total))
                && (fixedCost.HasValue ? row == costs.Find(fixedCost.Value) : row.Weight > 0)).ToArray();
            if (!passive && rows.Length == 0) throw new InvalidDataException("费用没有可用的已定价候选，请检查范围、锁定项和权重。");

            bool Fits(ShapeDefine shape) => shape.Score.HasValue && (size == null || shape.Cells.Count == size)
                && ShapeDefine.HasValidBody(shape.Cells) && ShapeDefine.HasValidExpansion(shape.Cells, shape.ExpansionCells)
                && (passive || !equal || rows.Any(row => row.Total == shape.Cells.Count));
            ShapeDefine selected;
            if (fixedShape != null)
            {
                if (!snapshot.Shapes.TryGetValue(fixedShape, out selected) || !Fits(selected))
                    throw new InvalidDataException($"形状 {fixedShape} 无效、缺少 Score 或不匹配费用范围。");
            }
            else selected = DrawShape(snapshot.Shapes.Values.Where(Fits), rng);
            if (passive || fixedCost.HasValue) return (selected.ID, fixedCost.GetValueOrDefault());

            // 每个结构只占一次权重。抽中以后再等概率取一个具体配色。
            if (!TryPickWeighted(rows.Where(row => !equal || row.Total == selected.Cells.Count), row => row.Weight, rng, out var picked))
                throw new InvalidDataException("费用没有符合规格的正权重候选。");
            var variants = costs.EnumerateCosts(picked.ID);
            return (selected.ID, variants[variants.Count == 1 ? 0 : rng.Range(0, variants.Count)]);
        }
    }
}
