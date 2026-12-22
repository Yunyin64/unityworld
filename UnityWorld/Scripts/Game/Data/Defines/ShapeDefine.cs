using UnityWorld.Core;

namespace UnityWorld.Game.Data
{
    /// <summary>卡牌未旋转时的局部轴坐标，X 沿右，Y 沿右下。实际行列由落点决定。</summary>
    public sealed class ShapeDefine : DefineBase
    {
        /// <summary>本体两轴的最小值各为零，允许原点是空角。</summary>
        public List<BackpackCell> Cells { get; set; } = [];

        /// <summary>本命物的额外有效格，沿用本体的局部原点，允许负偏移。</summary>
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
