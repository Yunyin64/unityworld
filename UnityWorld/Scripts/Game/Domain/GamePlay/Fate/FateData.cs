namespace UnityWorld.Game.Domain
{
    /// <summary>NPC 命盘数据的根节点。</summary>
    public class FateData
    {
        /// <summary>八卦分支。</summary>
        public BaGuaData BaGua { get; set; } = new();

        /// <summary>五行分支。</summary>
        public WuXingData WuXing { get; set; } = new();

        /// <summary>命星宫分支。</summary>
        public MingXingGongData MingXingGong { get; set; } = new();

        /// <summary>八卦分支的数据。</summary>
        public class BaGuaData
        {
        }

        /// <summary>五行分支的数据。</summary>
        public class WuXingData
        {
            /// <summary>年柱干支，尚未排盘时为空。</summary>
            public GanZhi? YearPillar { get; set; }

            /// <summary>月柱干支，尚未排盘时为空。</summary>
            public GanZhi? MonthPillar { get; set; }

            /// <summary>日柱干支，尚未排盘时为空。</summary>
            public GanZhi? DayPillar { get; set; }

            /// <summary>时柱干支，尚未排盘时为空。</summary>
            public GanZhi? HourPillar { get; set; }

            /// <summary>从年柱干支推得的纳音，年柱为空时返回空。</summary>
            public NaYin? YearNaYin => GetNaYin(YearPillar);

            /// <summary>从月柱干支推得的纳音，月柱为空时返回空。</summary>
            public NaYin? MonthNaYin => GetNaYin(MonthPillar);

            /// <summary>从日柱干支推得的纳音，日柱为空时返回空。</summary>
            public NaYin? DayNaYin => GetNaYin(DayPillar);

            /// <summary>从时柱干支推得的纳音，时柱为空时返回空。</summary>
            public NaYin? HourNaYin => GetNaYin(HourPillar);

            private static NaYin? GetNaYin(GanZhi? pillar)
            {
                // 两个枚举都从 0 开始，相邻两组干支共用一个纳音。
                return pillar is GanZhi value && (uint)value <= (uint)GanZhi.GuiHai
                    ? (NaYin)((int)value / 2)
                    : null;
            }
        }

        /// <summary>命星宫分支的数据。</summary>
        public class MingXingGongData
        {
        }
    }
}
