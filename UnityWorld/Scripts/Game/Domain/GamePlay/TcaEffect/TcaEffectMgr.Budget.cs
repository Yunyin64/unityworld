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
            var snapshot = CurrentCatalog();
            var price = Price(snapshot, card.SizeShape, TcaCost.FromManaCost(card.ManaCost), card.Keywords.Contains("Passive"), totals, equal);
            // 单张报价调用方要求有效数值。批量报价直接使用每条结果，不能把无效报价当成零分。
            return price.Value ?? throw new InvalidDataException(price.Issue);
        }

        private static ((double Space, double Adjustment, double Total)? Value, string Issue) Price(
            CatalogSnapshot snapshot, string shapeId, TcaCost cost, bool passive, IReadOnlyCollection<int>? totals, bool equal)
        {
            var card = new CardDefine { SizeShape = shapeId };
            if (card.GetSize(snapshot.Shapes.GetValueOrDefault) is not int size)
                return (null, $"形状 {shapeId} 缺失或不合法。");
            if (snapshot.Shapes[shapeId].Score is not double space || !double.IsFinite(space))
                return (null, $"形状 {shapeId} 缺少有效 Score。");
            if (cost.HasNegativeCount) return (null, "灵元费用不能为负数。");
            if (passive)
            {
                if (cost != default) return (null, "常驻被动应使用空费用。");
                return ((space, 0, space), "");
            }
            if (cost == default) return (null, "付费卡至少需要一份费用。");
            var row = snapshot.Costs.FindEnabled(cost);
            if (row == null) return (null, $"费用 {cost} 未配置或已停用。");
            if (equal && size != row.Total || totals != null && !totals.Contains(row.Total))
                return (null, $"{size} 格 {row.Total} 费不在本次配表范围。");
            if (row.Score is not double adjustment) return (null, $"费用 {row.ID} 缺少 Score。");
            return ((space, adjustment, space + adjustment), "");
        }

        /// <summary>锁定一个基础端口及已填实参，对每个成本独立选择最贴近预算的合法档位。</summary>
        public IReadOnlyList<(string ShapeId, TcaCost Cost, double? Budget, TcaEffectResult? Result, string Error)> DrawVariants(
            TcaSlot locked, IEnumerable<string> shapes, IEnumerable<TcaCost> costs, bool equal = false)
        {
            var snapshot = CurrentCatalog();
            var shapeIds = shapes.Distinct().ToArray();
            var fees = costs.Distinct().ToArray();
            var results = new List<(string, TcaCost, double?, TcaEffectResult?, string)>();
            List<(string, TcaCost, double?, TcaEffectResult?, string)> RejectAll(string issue)
            {
                foreach (var shape in shapeIds)
                    foreach (var fee in fees) results.Add((shape, fee, null, null, issue));
                return results;
            }
            TcaMode? mode = locked.Kind switch
            {
                APIType.Action => TcaMode.Action,
                APIType.Contest => TcaMode.Contest,
                APIType.Aura => TcaMode.Aura,
                _ => null
            };
            if (mode == null) return RejectAll("批量制卡需要选择动作、拼点或光环。");
            var template = CreateTemplate(mode.Value, null);
            var entry = Candidates(snapshot.Slots, template.Effects[0], 0).FirstOrDefault(e => e.Id == locked.TemplateId);
            if (entry == null) return RejectAll($"素材 {locked.TemplateId} 无法单独作为基础效果。");
            var options = Completions(entry, default, locked, false)
                .Select(slot => (Slot: slot, Score: NodeScore(slot, entry)!.Value * entry.Multiplier))
                .OrderByDescending(item => item.Score).ToArray();
            if (options.Length == 0) return RejectAll("锁定参数没有相容档位。");
            foreach (string shape in shapeIds)
            {
                int? size = new CardDefine { SizeShape = shape }.GetSize(snapshot.Shapes.GetValueOrDefault);
                foreach (var fee in fees)
                {
                    // 等费筛选只排除占格数不同的组合。非法费用仍须显示原因，不能中断其它组合。
                    if (equal && mode != TcaMode.Aura && size.HasValue && !fee.HasNegativeCount &&
                        size.Value != (long)fee.Jin + fee.Mu + fee.Shui + fee.Huo + fee.Tu + fee.Generic) continue;
                    var price = Price(snapshot, shape, fee, mode == TcaMode.Aura, null, equal);
                    if (!price.Value.HasValue)
                    {
                        results.Add((shape, fee, null, null, price.Issue));
                        continue;
                    }
                    var budget = price.Value.Value.Total;
                    var choice = options.FirstOrDefault(item => item.Score <= budget);
                    if (choice.Slot == null)
                    {
                        results.Add((shape, fee, budget, null, $"最低 {options[^1].Score:0.##} 分，还缺 {options[^1].Score - budget:0.##} 分。"));
                        continue;
                    }
                    template.Effects[0].Slots[0] = choice.Slot;
                    var result = Evaluate(snapshot, template.Copy());
                    if (result.Score <= budget) results.Add((shape, fee, budget, result, ""));
                    else results.Add((shape, fee, budget, null, "档位未通过预算复核。"));
                }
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
                throw new InvalidDataException("付费卡至少需要一份费用。");
            if (!passive && fixedCost.HasValue) costs.GetScore(fixedCost.Value);
            var rows = costs.Patterns.Where(row => row.Score.HasValue && (totals == null || totals.Contains(row.Total))
                && (fixedCost.HasValue ? row == costs.Find(fixedCost.Value) : row.Weight > 0)).ToArray();
            if (!passive && rows.Length == 0) throw new InvalidDataException("费用没有可用的已定价候选，请检查范围、锁定项和权重。");

            bool Fits(ShapeDefine shape) => shape.Type == ShapeType.Card && shape.Score.HasValue && (size == null || shape.Cells.Count == size)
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
