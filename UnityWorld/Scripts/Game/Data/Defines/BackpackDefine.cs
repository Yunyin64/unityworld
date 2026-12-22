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

    /// <summary>公开锚点，从 (1,1) 起。</summary>
    [method: JsonConstructor]
    public readonly record struct BackpackPosition(int X, int Y)
    {
        /// <inheritdoc/>
        public override string ToString() => $"({X},{Y})";
    }

    /// <summary>背包的公开锚点、内部错行格与六边形轴坐标换算。</summary>
    public static class BackpackCoordinates
    {
        /// <summary>将场内的公开坐标转换为从零起的内部格。</summary>
        public static BackpackCell ToCell(BackpackPosition position)
        {
            if (position.X < 1 || position.Y < 1)
                throw new InvalidOperationException($"背包公开坐标必须从 (1,1) 起：{position}。");
            return new(position.X - 1, position.Y - 1);
        }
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

        /// <summary>按公开锚点投影本体。</summary>
        public static List<BackpackCell> GetCells(BackpackPosition position, IEnumerable<BackpackCell> shape, BackpackCell mainOrigin = default)
        {
            var body = shape as IReadOnlyList<BackpackCell> ?? shape.ToArray();
            return GetCells(ToCell(position), body, body, mainOrigin);
        }

        /// <summary>把本体或扩展格投影到盘面。target 对齐抓取格，未抓取时对齐本体外接框左上角。</summary>
        public static List<BackpackCell> GetCells(BackpackCell target, IReadOnlyList<BackpackCell> body,
            IEnumerable<BackpackCell> cells, BackpackCell mainOrigin, BackpackCell? grabbed = null)
        {
            if (body.Count == 0) throw new InvalidOperationException("卡形必须有本体格。");
            if (grabbed is { } grab && !body.Contains(grab))
                throw new InvalidOperationException($"抓取格 {grab} 不在卡牌本体上。");

            var (q, r) = ToAxial(target, mainOrigin);
            // 起始行的奇偶决定各行向右错几列。扩展格沿用本体算出的同一个支点。
            var pivot = grabbed ?? new BackpackCell(body.Min(c => c.X + ((c.Y + (r & 1)) >> 1)), 0);
            return cells.Select(c => FromAxial((q + c.X - pivot.X, r + c.Y - pivot.Y), mainOrigin)).ToList();
        }

        /// <summary>根据摆放朝向计算卡定义的本体与扩展格。</summary>
        public static List<BackpackCell> RotateShape(CardDefine card, Func<string, ShapeDefine?> findShape,
            BackpackRotation rotation, out List<BackpackCell> expansion)
        {
            var body = card.GetShape(findShape, out var initialExpansion);
            expansion = Rotate(body, initialExpansion, rotation);
            return Rotate(body, body, rotation);
        }

        /// <summary>局部两轴每次顺时针转 60°，仅用本体归零，保留格子顺序和扩展负偏移。</summary>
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

            var turned = body.Select(Turn).ToArray();
            int left = turned.Min(c => c.X), top = turned.Min(c => c.Y);
            return (ReferenceEquals(body, cells) ? turned : cells.Select(Turn))
                .Select(c => new BackpackCell(c.X - left, c.Y - top)).ToList();
        }

        /// <summary>从原点沿向右的轴生成横条本体。</summary>
        public static List<BackpackCell> HorizontalShape(int size)
        {
            if (size < 1) throw new InvalidOperationException("卡牌 Size 必须为正数，旧零格定义需要明确迁移。");
            return Enumerable.Range(0, size).Select(x => new BackpackCell(x, 0)).ToList();
        }
    }

    /// <summary>主功法某一级的空间及主卡固定位置；空 ValidCells 表示完整矩形。</summary>
    public class BackpackLevelDefine
    {
        public int Level { get; set; } = 1;
        public int Width { get; set; }
        public int Height { get; set; }
        public List<BackpackCell> ValidCells { get; set; } = [];
        public List<BackpackCell> MainCardCells { get; set; } = [];

        /// <summary>扩圈使用的本体格，配置相对原主包，合成后相对最终盘面。</summary>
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
            var cells = ValidCells.Count == 0
                ? Enumerable.Range(0, Height).SelectMany(y => Enumerable.Range(0, Width).Select(x => new BackpackCell(x, y))).ToList()
                : ValidCells;
            if (cells.Distinct().Count() != cells.Count || cells.Any(c => c.X < 0 || c.Y < 0 || c.X >= Width || c.Y >= Height))
                throw new InvalidOperationException("背包有效格重复或越界。");
            if (MainCardCells.Count == 0 || MainCardCells.Distinct().Count() != MainCardCells.Count || MainCardCells.Any(c => !cells.Contains(c)))
                throw new InvalidOperationException("主功法固定格必须非空、不重复且位于有效空间内。");
            if (ScanCenter is { } center && !MainCardCells.Contains(center))
                throw new InvalidOperationException($"ScanCenter {center} 必须位于主功法本体格内。");
            if (CellOverrides == null || CellOverrides.Select(cell => (cell.X, cell.Y)).Distinct().Count() != CellOverrides.Count ||
                CellOverrides.Any(cell => !cells.Contains(new(cell.X, cell.Y))) ||
                EquipmentCells.Any(MainCardCells.Contains))
                throw new InvalidOperationException("装备格重复、越界或与主功法固定格重叠。");
            return cells.ToHashSet();
        }

        public BackpackLevelDefine Clone() => new()
        {
            Level = Level, Width = Width, Height = Height, ScanCenter = ScanCenter,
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
