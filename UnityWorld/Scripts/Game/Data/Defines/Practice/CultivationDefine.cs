using System.Text.Json;
using System.Text.Json.Serialization;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// 功法定义：包含道途类型、境界等级、修炼节点序列、核心效果
    /// </summary>
    public class CultivationDefine : DefineBase
    {
        /// <summary>作为出战主功法时使用的扫法，同一门功法的各级共用。</summary>
        public BackpackScanMode ScanMode { get; set; }

        /// <summary>一级背包形状 ID。</summary>
        public string BackpackShape { get; set; } = "";

        /// <summary>额外等级独立引用形状。</summary>
        public List<BackpackShapeLevel> BackpackLevels { get; set; } = [];

        /// <summary>保留 Mod 附加字段，校验误填的布局字段。</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }

        /// <summary>运行时从世界已加载的同 ID 卡和形状表解析。</summary>
        public BackpackLevelDefine GetBackpackDefinition(int level) =>
            GetBackpackDefinition(level, CardDefineMgr.Instance.Get(ID), ShapeDefineMgr.Instance.Get);

        /// <summary>用当前目录或草稿卡的初始朝向对齐背包，生成独立盘面。</summary>
        public BackpackLevelDefine GetBackpackDefinition(int level, CardDefine? card, Func<string, ShapeDefine?> findShape)
        {
            if (!Enum.IsDefined(ScanMode))
                throw new InvalidOperationException($"功法 {ID} 等级 {level} 缺少或无法识别 ScanMode（{(int)ScanMode}）。");
            if (string.IsNullOrWhiteSpace(BackpackShape))
                throw new InvalidOperationException($"功法 {ID} 等级 1 缺少 BackpackShape。");
            if (Extra?.Keys.FirstOrDefault(ShapeDefine.IsLayoutField) is { } field)
                throw new InvalidOperationException($"功法 {ID} 不允许配置 {field}。");
            var seen = new HashSet<int>();
            string? shapeId = level == 1 ? BackpackShape : null;
            foreach (var item in BackpackLevels)
            {
                if (item.Level <= 1 || !seen.Add(item.Level) || string.IsNullOrWhiteSpace(item.BackpackShape))
                    throw new InvalidOperationException($"功法 {ID} 等级 {item.Level} 的 BackpackShape {item.BackpackShape} 无效，额外等级必须大于 1 且唯一。");
                if (item.Extra?.Keys.FirstOrDefault(k => ShapeDefine.IsLayoutField(k) || k.Equals("ScanMode", StringComparison.OrdinalIgnoreCase)) is { } key)
                    throw new InvalidOperationException($"功法 {ID} 等级 {item.Level} 不允许配置 {key}。");
                if (item.Level == level) shapeId = item.BackpackShape;
            }

            string source = $"功法 {ID} 等级 {level} BackpackShape {shapeId}";
            if (shapeId == null || findShape(shapeId) is not { Type: ShapeType.Backpack } shape)
                throw new InvalidOperationException($"{source} 必须引用存在的 Backpack 形状。");
            if (card == null) throw new InvalidOperationException($"{source} 缺少对应的功法卡。");
            shape.Validate();

            // 行号从轮廓顶部开始。所有格和原点使用同一个错行基准，只有有效格决定边界。
            int top = shape.Cells.Min(c => c.Y);
            int left = shape.Cells.Min(c => c.X + ((c.Y - top) >> 1));
            BackpackCell Project(int x, int y) => BackpackCoordinates.FromAxial((x - left, y - top));
            var valid = shape.Cells.Select(c => Project(c.X, c.Y)).ToList();
            var layout = new BackpackLevelDefine
            {
                Level = level, Center = Project(0, 0), ValidCells = valid,
                Width = valid.Max(c => c.X) + 1, Height = valid.Max(c => c.Y) + 1,
                ScanCenter = ScanMode == BackpackScanMode.Outward ? Project(0, 0) : null,
                MainCardCells = card.GetShape(findShape).Select(c => Project(c.X, c.Y)).ToList()
            };
            foreach (var marker in shape.CellOverrides)
            {
                var cell = Project(marker.X, marker.Y);
                layout.CellOverrides.Add(new() { X = cell.X, Y = cell.Y, IsEquipCell = true });
            }
            foreach (var cell in layout.MainCardCells)
                if (!valid.Contains(cell) || layout.EquipmentCells.Contains(cell))
                    throw new InvalidOperationException($"{source} 与卡形 {card.SizeShape} 对齐后，本体格 {BackpackCoordinates.ToPosition(cell)} 越界或覆盖装备格。");
            return layout;
        }

        /// <summary>功法描述</summary>
        public string Desc { get; set; } = "";

        /// <summary>所属道途类型</summary>
        public PracticePath PathType { get; set; } = PracticePath.None;

        /// <summary>适用境界等级（0 表示通用，可跨境界修炼）</summary>
        public int RealmLevel { get; set; } = 0;

        /// <summary>修炼点数上限（功法修炼满需要的总点数）</summary>
        public int MaxPoint { get; set; } = 100;

        /// <summary>完整度（功法完整性，0-1，影响修炼效果）</summary>
        public float Completeness { get; set; } = 1.0f;

        /// <summary>修炼节点序列</summary>
        public CultivationPointDefine[] Points { get; set; } = [];
    }
}
