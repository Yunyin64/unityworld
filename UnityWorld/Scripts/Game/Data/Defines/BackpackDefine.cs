using System.Text.Json.Serialization;

namespace UnityWorld.Game.Data
{
    /// <summary>背包内部格子，从 (0,0) 起。相等比较按坐标定位，不包含用途标记。</summary>
    [method: JsonConstructor]
    public readonly record struct BackpackCell(int X, int Y)
    {
        /// <summary>该格可以让覆盖它的法宝装备。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool IsEquipCell { get; init; }
        /// <summary>该格用于主功法固定占位。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool IsMainCard { get; init; }
        /// <summary>该格属于本命物本体。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool IsVitalCard { get; init; }
        /// <summary>该格是本命物提供的额外摆放空间。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool IsExpansionCell { get; init; }

        /// <summary>判断两个格子是否处在同一坐标。</summary>
        public bool Equals(BackpackCell other) => X == other.X && Y == other.Y;
        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(X, Y);
        /// <inheritdoc/>
        public override string ToString() => $"({X},{Y})";
    }

    /// <summary>卡牌中心的公开位置，左上格为 (1,1)，中心可在包外。</summary>
    [method: JsonConstructor]
    public readonly record struct BackpackPosition(int X, int Y)
    {
        /// <inheritdoc/>
        public override string ToString() => $"({X},{Y})";
    }

    /// <summary>找位时如何处理灵元和灵尘。已有卡牌始终阻挡。</summary>
    public enum BackpackPlacementRule
    {
        /// <summary>所有本体格都必须为空。</summary>
        EmptyOnly,
        /// <summary>全盘没有完整纯空位时才允许覆盖资源。</summary>
        PreferEmpty,
        /// <summary>允许覆盖资源，所有合法位置同等参与选择。</summary>
        AllowResources
    }

    /// <summary>背包的公开位置、内部错行格与六边形轴坐标换算。</summary>
    public static class BackpackCoordinates
    {
        /// <summary>将场内的公开坐标转换为从零起的内部格。</summary>
        public static BackpackCell ToCell(BackpackPosition position) => new(checked(position.X - 1), checked(position.Y - 1));

        /// <summary>内部格对应的公开坐标，包外候选可小于 1。</summary>
        public static BackpackPosition ToPosition(BackpackCell cell) => new(cell.X + 1, cell.Y + 1);

        /// <summary>相对原主包换算为向右、右下两轴。右移让负奇数行也向下整除。</summary>
        public static (int Q, int R) ToAxial(BackpackCell cell, BackpackCell mainOrigin = default)
        {
            int r = cell.Y - mainOrigin.Y;
            return (cell.X - mainOrigin.X - (r >> 1), r);
        }

        /// <summary>将轴坐标还原为合成盘的内部格。</summary>
        public static BackpackCell FromAxial((int Q, int R) axial, BackpackCell mainOrigin = default) =>
            new(axial.Q + (axial.R >> 1) + mainOrigin.X, axial.R + mainOrigin.Y);

        /// <summary>从右起顺时针取六邻，依次为右、右下、左下、左、左上、右上。</summary>
        public static BackpackCell Neighbor(BackpackCell cell, int direction, BackpackCell mainOrigin = default)
        {
            var (q, r) = ToAxial(cell, mainOrigin);
            return FromAxial(direction switch
            {
                0 => (q + 1, r), 1 => (q, r + 1), 2 => (q - 1, r + 1),
                3 => (q - 1, r), 4 => (q, r - 1), 5 => (q + 1, r - 1),
                _ => throw new ArgumentOutOfRangeException(nameof(direction))
            }, mainOrigin);
        }

        /// <summary>六边格距取三条轴上最大步差，忽略边界与阻挡。</summary>
        public static int Distance(BackpackCell a, BackpackCell b, BackpackCell mainOrigin = default)
        {
            var (q, r) = ToAxial(a, mainOrigin);
            var (x, y) = ToAxial(b, mainOrigin);
            return Math.Max(Math.Max(Math.Abs(q - x), Math.Abs(r - y)), Math.Abs(q - x + r - y));
        }

        /// <summary>本体和扩展都以同一个公开中心为基准，中心本身可以在包外。</summary>
        public static List<BackpackCell> GetCells(BackpackPosition position, IEnumerable<BackpackCell> cells, BackpackCell mainOrigin = default)
        {
            var center = ToAxial(ToCell(position), mainOrigin);
            return cells.Select(c => Project(center, c, mainOrigin)).ToList();
        }

        private static BackpackCell Project((int Q, int R) center, BackpackCell offset, BackpackCell mainOrigin) =>
            FromAxial((center.Q + offset.X, center.R + offset.Y), mainOrigin);

        /// <summary>将一个已旋转的本体偏移对准实际格，反求实例中心。</summary>
        public static BackpackPosition CenterAt(BackpackCell target, BackpackCell offset, BackpackCell mainOrigin = default)
        {
            var (q, r) = ToAxial(target, mainOrigin);
            return ToPosition(FromAxial((q - offset.X, r - offset.Y), mainOrigin));
        }

        /// <summary>按中心行列返回整张形状能放下的位置。指定 at 时只检查该中心，中心本身可以在包外。</summary>
        public static IEnumerable<BackpackPosition> FindPlacements(
            IReadOnlyDictionary<(int X, int Y), BackpackCell> board, IReadOnlyList<BackpackCell> shape,
            Func<BackpackCell, bool> occupied, BackpackCell mainOrigin = default,
            BackpackPlacementRule rule = BackpackPlacementRule.EmptyOnly, Func<BackpackCell, bool>? hasResource = null,
            BackpackPosition? at = null)
        {
            // 同一个本体格逐一对齐有效格，空心形状也能枚举出所有中心，每个中心只出现一次。
            IEnumerable<BackpackPosition> centers = at.HasValue ? [at.Value] :
                board.Values.Select(cell => CenterAt(cell, shape[0], mainOrigin)).OrderBy(p => p.Y).ThenBy(p => p.X);
            return FindPlacements(centers, shape, cell => !board.ContainsKey((cell.X, cell.Y)) || occupied(cell),
                mainOrigin, rule, hasResource);
        }

        /// <summary>按调用方给出的候选顺序检查每个本体格。可延伸的卡架按自身边界提供候选中心。</summary>
        public static IEnumerable<BackpackPosition> FindPlacements(
            IEnumerable<BackpackPosition> centers, IReadOnlyList<BackpackCell> shape,
            Func<BackpackCell, bool> blocked, BackpackCell mainOrigin = default,
            BackpackPlacementRule rule = BackpackPlacementRule.EmptyOnly, Func<BackpackCell, bool>? hasResource = null)
        {
            if (shape.Count == 0) yield break;
            List<BackpackPosition>? fallback = null;
            bool foundEmpty = false;
            foreach (var position in centers)
            {
                var center = ToAxial(ToCell(position), mainOrigin);
                bool fits = true, coversResource = false;
                for (int i = 0; i < shape.Count; i++)
                {
                    var cell = Project(center, shape[i], mainOrigin);
                    if (blocked(cell)) { fits = false; break; }
                    if (rule == BackpackPlacementRule.AllowResources || hasResource?.Invoke(cell) != true) continue;
                    if (rule == BackpackPlacementRule.EmptyOnly) { fits = false; break; }
                    coversResource = true;
                }
                if (!fits) continue;
                if (coversResource)
                {
                    if (!foundEmpty) (fallback ??= []).Add(position);
                    continue;
                }
                foundEmpty = true;
                yield return position;
            }
            if (!foundEmpty && fallback != null)
                foreach (var position in fallback) yield return position;
        }

        /// <summary>根据摆放朝向计算卡定义的本体与扩展格。</summary>
        public static List<BackpackCell> RotateShape(CardDefine card, Func<string, ShapeDefine?> findShape,
            BackpackRotation rotation, out List<BackpackCell> expansion)
        {
            var body = card.GetShape(findShape, out var initialExpansion);
            expansion = Rotate(body, initialExpansion, rotation);
            return Rotate(body, body, rotation);
        }

        /// <summary>局部两轴每次顺时针转 60°，绕原点转动，保留格子顺序和扩展负偏移。</summary>
        public static List<BackpackCell> Rotate(IReadOnlyList<BackpackCell> body, IEnumerable<BackpackCell> cells, BackpackRotation rotation)
        {
            if (rotation is < BackpackRotation.None or > BackpackRotation.Clockwise300)
                throw new InvalidOperationException($"无效的背包摆放朝向 {rotation}。");
            if (body.Count == 0) throw new InvalidOperationException("卡形必须有本体格。");
            if (rotation == BackpackRotation.None) return [.. cells];

            BackpackCell Turn(BackpackCell cell)
            {
                for (int step = 0; step < (int)rotation; step++)
                    cell = new(-cell.Y, cell.X + cell.Y);
                return cell;
            }

            return cells.Select(Turn).ToList();
        }

        /// <summary>从原点沿向右的轴生成横条本体。</summary>
        public static List<BackpackCell> HorizontalShape(int size)
        {
            if (size < 1) throw new InvalidOperationException("卡牌 Size 必须为正数，旧零格定义需要明确迁移。");
            return Enumerable.Range(0, size).Select(x => new BackpackCell(x, 0)).ToList();
        }
    }

    /// <summary>主功法某一级的空间及主卡固定位置。</summary>
    public class BackpackLevelDefine
    {
        public int Level { get; set; } = 1;
        public int Width { get; set; }
        public int Height { get; set; }
        /// <summary>背包局部零点在当前盘面的内部坐标。</summary>
        public BackpackCell Center { get; set; }
        public List<BackpackCell> ValidCells { get; set; } = [];
        public List<BackpackCell> MainCardCells { get; set; } = [];

        /// <summary>扩圈使用的盘面中心，直扫不使用。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public BackpackCell? ScanCenter { get; set; }

        /// <summary>原包中需要额外标记的格子，按内部坐标配置。</summary>
        public List<BackpackCellDefine> CellOverrides { get; set; } = [];

        /// <summary>从特殊格的属性读取装备格坐标。</summary>
        [JsonIgnore]
        public IEnumerable<BackpackCell> EquipmentCells => CellOverrides
            .Where(cell => cell.IsEquipCell).Select(cell => new BackpackCell(cell.X, cell.Y));

        /// <summary>解析并校验有效空间；返回独立集合，不能修改原始定义。</summary>
        public HashSet<BackpackCell> GetValidCells()
        {
            if (Level < 1 || Width < 1 || Height < 1)
                throw new InvalidOperationException("背包等级、宽、高必须为正数。");
            var cells = ValidCells;
            if (cells.Count == 0) throw new InvalidOperationException("背包有效格不能为空。");
            if (cells.Distinct().Count() != cells.Count || cells.Any(c => c.X < 0 || c.Y < 0 || c.X >= Width || c.Y >= Height))
                throw new InvalidOperationException("背包有效格重复或越界。");
            if (MainCardCells.Count == 0 || MainCardCells.Distinct().Count() != MainCardCells.Count || MainCardCells.Any(c => !cells.Contains(c)))
                throw new InvalidOperationException("主功法固定格必须非空、不重复且位于有效空间内。");
            if (CellOverrides == null || CellOverrides.Select(cell => (cell.X, cell.Y)).Distinct().Count() != CellOverrides.Count ||
                CellOverrides.Any(cell => !cells.Contains(new(cell.X, cell.Y))) ||
                EquipmentCells.Any(MainCardCells.Contains))
                throw new InvalidOperationException("装备格重复、越界或与主功法固定格重叠。");
            return cells.ToHashSet();
        }

        public BackpackLevelDefine Clone() => new()
        {
            Level = Level, Center = Center, Width = Width, Height = Height, ScanCenter = ScanCenter,
            ValidCells = [.. ValidCells], MainCardCells = [.. MainCardCells], CellOverrides = CellOverrides.Select(cell => cell.Clone()).ToList()
        };
    }
    /// <summary>功法布局中单个特殊格的配置。</summary>
    public sealed class BackpackCellDefine
    {
        /// <summary>内部横坐标。</summary>
        public int X { get; set; }
        /// <summary>内部纵坐标。</summary>
        public int Y { get; set; }
        /// <summary>是否标记为装备格。</summary>
        public bool IsEquipCell { get; set; }
        /// <summary>复制配置，避免调用方修改共享定义。</summary>
        public BackpackCellDefine Clone() => (BackpackCellDefine)MemberwiseClone();
    }
}
