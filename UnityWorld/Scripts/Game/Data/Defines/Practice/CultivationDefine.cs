namespace UnityWorld.Game.Data
{
    /// <summary>
    /// 功法定义：包含道途类型、境界等级、修炼节点序列、核心效果
    /// </summary>
    public class CultivationDefine : DefineBase
    {
        /// <summary>作为出战主功法时使用的扫法，同一门功法的各级共用。</summary>
        public BackpackScanMode ScanMode { get; set; }

        public int BackpackWidth { get; set; } = 5;
        public int BackpackHeight { get; set; } = 5;
        /// <summary>显式等级布局优先；缺省主功法固定在公开坐标 (3,3)。</summary>
        public List<BackpackLevelDefine> BackpackLevels { get; set; } = [];

        /// <summary>取得指定等级的完整矩形布局和固定主功法格。</summary>
        public BackpackLevelDefine GetBackpackDefinition(int level)
        {
            BackpackLevelDefine layout;
            if (!Enum.IsDefined(ScanMode))
                throw new InvalidOperationException($"功法 {ID} 等级 {level} 缺少或无法识别 ScanMode（{(int)ScanMode}）。");
            if (BackpackLevels.Count > 0)
            {
                var matching = BackpackLevels.Where(d => d.Level == level).ToList();
                if (matching.Count != 1) throw new InvalidOperationException($"功法 {ID} 等级 {level} 必须有唯一背包布局。");
                layout = matching[0].Clone();
            }
            else
            {
                if (level != 1) throw new InvalidOperationException($"功法 {ID} 没有等级 {level} 的背包布局。");
                layout = new BackpackLevelDefine { Width = BackpackWidth, Height = BackpackHeight, MainCardCells = [BackpackCoordinates.ToCell(new(3, 3))] };
            }

            try
            {
                if (layout.ValidCells.Count > 0 && layout.ValidCells.Count != (long)layout.Width * layout.Height)
                    throw new InvalidOperationException("有效格必须覆盖整个矩形。");
                // 在返回的布局副本上解析唯一圆心，不回写配置，也不从外接框猜多格圆心。
                if (ScanMode != BackpackScanMode.Outward) layout.ScanCenter = null;
                else if (layout.MainCardCells.Count == 1) layout.ScanCenter ??= layout.MainCardCells[0];
                else if (!layout.ScanCenter.HasValue)
                    throw new InvalidOperationException("扩圈功法须在本体内指定 ScanCenter。");
                layout.GetValidCells();
            }
            catch (InvalidOperationException exception)
            {
                throw new InvalidOperationException($"功法 {ID} 等级 {level} 的背包配置无效：{exception.Message}", exception);
            }
            return layout;
        }

        /// <summary>功法描述</summary>
        public string Desc { get; set; } = "";

        /// <summary>作为主功法时在闭关准备页展示的修炼规则，与功法本体的发动效果分开。</summary>
        public string PracticeDescription { get; set; } = "";

        /// <summary>闭关时每枚实际生成并落格的灵元贡献的运转点数。未配置的功法不计此项。</summary>
        public int PracticePointsPerGeneratedMana { get; set; }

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
