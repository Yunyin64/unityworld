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

    public static class BackpackCoordinates
    {
        public static BackpackCell ToCell(BackpackPosition position)
        {
            if (position.X < 1 || position.Y < 1)
                throw new InvalidOperationException($"背包公开坐标必须从 (1,1) 起：{position}。");
            return new(position.X - 1, position.Y - 1);
        }
        public static BackpackPosition ToPosition(BackpackCell cell) => new(cell.X + 1, cell.Y + 1);

        /// <summary>按公开锚点将相对形状转换为实际占格。</summary>
        public static List<BackpackCell> GetCells(BackpackPosition position, IEnumerable<BackpackCell> shape)
        {
            var origin = ToCell(position);
            return shape.Select(cell => new BackpackCell(checked(origin.X + cell.X), checked(origin.Y + cell.Y))).ToList();
        }

        /// <summary>根据摆放朝向计算卡定义的本体与扩展格。</summary>
        public static List<BackpackCell> RotateShape(CardDefine card, Func<string, ShapeDefine?> findShape,
            BackpackRotation rotation, out List<BackpackCell> expansion)
        {
            var body = card.GetShape(findShape, out var initialExpansion);
            expansion = Rotate(body, initialExpansion, rotation);
            return Rotate(body, body, rotation);
        }

        /// <summary>用本体外接框将本体格、扩展格或抓取格转到指定朝向，保留输入顺序。</summary>
        public static List<BackpackCell> Rotate(IReadOnlyList<BackpackCell> body, IEnumerable<BackpackCell> cells, BackpackRotation rotation)
        {
            if (rotation is < BackpackRotation.None or > BackpackRotation.Clockwise270)
                throw new InvalidOperationException($"无效的背包摆放朝向 {rotation}。");
            if (rotation == BackpackRotation.None) return [.. cells];

            int maxX = body.Max(cell => cell.X);
            int maxY = body.Max(cell => cell.Y);
            return cells.Select(cell => rotation switch
            {
                BackpackRotation.Clockwise90 => new BackpackCell(checked(maxY - cell.Y), cell.X),
                BackpackRotation.Clockwise180 => new BackpackCell(checked(maxX - cell.X), checked(maxY - cell.Y)),
                _ => new BackpackCell(cell.Y, checked(maxX - cell.X))
            }).ToList();
        }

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
            if (CellOverrides == null || CellOverrides.Select(cell => (cell.X, cell.Y)).Distinct().Count() != CellOverrides.Count ||
                CellOverrides.Any(cell => !cells.Contains(new(cell.X, cell.Y))) ||
                EquipmentCells.Any(MainCardCells.Contains))
                throw new InvalidOperationException("装备格重复、越界或与主功法固定格重叠。");
            return cells.ToHashSet();
        }

        public BackpackLevelDefine Clone() => new()
        {
            Level = Level, Width = Width, Height = Height,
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
