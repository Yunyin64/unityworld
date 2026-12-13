using UnityWorld.Core;

namespace UnityWorld.Game.Data
{
    /// <summary>从卡形外接矩形左上角起算的相对占格。</summary>
    public sealed class ShapeDefine : DefineBase
    {
        /// <summary>形状实际占用的格子，坐标从零起。</summary>
        public List<BackpackCell> Cells { get; set; } = [];

        /// <summary>本命物提供的额外有效格，沿用本体锚点并允许负偏移。</summary>
        public List<BackpackCell> ExpansionCells { get; set; } = [];

        /// <summary>制卡时本体占格提供的全部预算，未定价的形状仍可用于布局。</summary>
        public double? Score { get; set; }

        /// <summary>工作台抽形状的相对权重，零表示只供手选和枚举。</summary>
        public float Weight { get; set; } = 1f;

        internal static bool HasValidBody(List<BackpackCell>? cells) =>
            cells is { Count: > 0 } && cells.Distinct().Count() == cells.Count &&
            cells.All(cell => cell.X >= 0 && cell.Y >= 0) &&
            cells.Any(cell => cell.X == 0) && cells.Any(cell => cell.Y == 0);

        internal static bool HasValidExpansion(List<BackpackCell> cells, List<BackpackCell>? expansion) =>
            expansion != null && expansion.Distinct().Count() == expansion.Count && !expansion.Any(cells.Contains);
    }
}
