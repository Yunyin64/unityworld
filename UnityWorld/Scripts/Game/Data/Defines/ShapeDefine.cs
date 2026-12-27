using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Core;

namespace UnityWorld.Game.Data
{
    /// <summary>共享形状表的用途，零值表示未填写。</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ShapeType
    {
        /// <summary>卡牌本体及本命扩展。</summary>
        Card = 1,
        /// <summary>功法提供的背包及装备标记。</summary>
        Backpack = 2
    }

    /// <summary>局部轴坐标 X 向右、Y 向右下，以 (0,0) 为唯一中心。</summary>
    public sealed class ShapeDefine : DefineBase
    {
        /// <summary>由记录显式指定，和所在文件无关。</summary>
        public ShapeType Type { get; set; }

        /// <summary>背包在已有有效格上的装备标记。</summary>
        public List<BackpackCellDefine> CellOverrides { get; set; } = [];

        /// <summary>保留 Mod 附加字段，拒绝手填几何结果。</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }

        /// <summary>实际占格。允许负偏移，中心可为空。</summary>
        public List<BackpackCell> Cells { get; set; } = [];

        /// <summary>本命物的额外有效格，沿用本体的局部原点，允许负偏移。</summary>
        public List<BackpackCell> ExpansionCells { get; set; } = [];

        /// <summary>制卡时本体占格提供的全部预算，未定价的形状仍可用于布局。</summary>
        public double? Score { get; set; }

        /// <summary>工作台抽形状的相对权重，零表示只供手选和枚举。</summary>
        public float Weight { get; set; } = 1f;

        /// <summary>加载、离线审计、独立预算和保存共用同一套约束。</summary>
        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(ID) || Type is not (ShapeType.Card or ShapeType.Backpack))
                throw new InvalidOperationException($"形状 {ID} 必须填写 ID 和 Type (Card / Backpack)。");
            if (!HasValidBody(Cells))
                throw new InvalidOperationException($"形状 {ID} 的 Cells 本体格必须非空且无重复。");
            if (!HasValidExpansion(Cells, ExpansionCells) || Type == ShapeType.Backpack && ExpansionCells.Count > 0)
                throw new InvalidOperationException($"形状 {ID} 的扩展格仅限卡牌，不能缺失、重复或与本体重叠。");
            if (CellOverrides == null || Type == ShapeType.Card && CellOverrides.Count > 0 ||
                CellOverrides.Any(c => !c.IsEquipCell || !Cells.Contains(new(c.X, c.Y))) ||
                CellOverrides.Select(c => (c.X, c.Y)).Distinct().Count() != CellOverrides.Count)
                throw new InvalidOperationException($"形状 {ID} 的 CellOverrides 仅允许在背包有效格标记一次装备格。");
            if (Extra?.Keys.FirstOrDefault(IsLayoutField) is { } field)
                throw new InvalidOperationException($"形状 {ID} 不允许配置 {field}。");
        }

        internal static bool IsLayoutField(string key) => key.ToLowerInvariant() is
            "center" or "scancenter" or "maincardcells" or "validcells" or "backpackwidth" or "backpackheight" or
            "width" or "height" or "cells" or "celloverrides" or "expansioncells";

        internal static bool HasValidBody(List<BackpackCell>? cells) =>
            cells is { Count: > 0 } && cells.Distinct().Count() == cells.Count;

        internal static bool HasValidExpansion(List<BackpackCell> cells, List<BackpackCell>? expansion) =>
            expansion != null && expansion.Distinct().Count() == expansion.Count && !expansion.Any(cells.Contains);
    }
}
