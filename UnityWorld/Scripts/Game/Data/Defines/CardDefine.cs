using System.Text.Json.Serialization;
using UnityWorld.Core;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// Card 手配定义：描述一张具体卡牌的完整数据。
    /// 持有一组 EffectDefine 的引用，是手配卡牌的入口。
    /// 动态生成的卡牌不需要 CardDefine，由代码逻辑直接构造 CardData。
    /// </summary>
    public class CardDefine : DefineBase
    {
        /// <summary>卡面效果区展示的规则文案。</summary>
        [JsonPropertyName("desc")]
        public string Desc { get; set; } = "";

        /// <summary>稀有度等级（0=普通，1=非常规，2=稀有，3=传说）</summary>
        [JsonPropertyName("rarity")]
        public int Rarity { get; set; } = 0;

        /// <summary>必填的形状定义 ID。本体格数决定 SP 占用。</summary>
        public string SizeShape { get; set; } = "";

        /// <summary>从运行时目录解析形状，返回独立坐标列表。</summary>
        public List<BackpackCell> GetShape() => GetShape(out _);

        /// <summary>从运行时目录解析形状，分别返回本体和扩展格的副本。</summary>
        public List<BackpackCell> GetShape(out List<BackpackCell> expansionCells) =>
            GetShape(id => ShapeDefineMgr.Instance?.Get(id), out expansionCells);

        /// <summary>从调用方的数据目录解析形状，编辑器和战斗共用此校验。</summary>
        public List<BackpackCell> GetShape(Func<string, ShapeDefine?> findShape) => GetShape(findShape, out _);

        /// <summary>读取指定目录中合法形状的本体格数。形状无效时没有占格值。</summary>
        public int? GetSize(Func<string, ShapeDefine?> findShape) => ResolveShape(findShape).Shape?.Cells.Count;

        /// <summary>一次读取并校验同一形状的本体和扩展格。</summary>
        public List<BackpackCell> GetShape(Func<string, ShapeDefine?> findShape, out List<BackpackCell> expansionCells)
        {
            var (definition, error) = ResolveShape(findShape);
            if (definition == null) throw new InvalidOperationException(error);
            expansionCells = [.. definition.ExpansionCells];
            return [.. definition.Cells];
        }

        private (ShapeDefine? Shape, string? Error) ResolveShape(Func<string, ShapeDefine?> findShape)
        {
            if (string.IsNullOrWhiteSpace(SizeShape))
                return (null, $"卡 {ID} 必须填写 SizeShape。");
            var definition = findShape(SizeShape);
            if (definition == null)
                return (null, $"卡 {ID} 引用了不存在的形状 {SizeShape}。");
            if (definition.Type != ShapeType.Card)
                return (null, $"卡 {ID} 的 SizeShape {SizeShape} 必须引用 Card 形状。");
            if (!ShapeDefine.HasValidBody(definition.Cells))
                return (null, $"卡 {ID} 的形状 {SizeShape} 必须有本体格且无重复。");
            if (!ShapeDefine.HasValidExpansion(definition.Cells, definition.ExpansionCells))
                return (null, $"卡 {ID} 的形状 {SizeShape} 的扩展格缺失、重复或与本体重叠。");
            return (definition, null);
        }

        /// <summary>弹药容量。Amount 关键词要求正数上限，每场战斗从满弹开始。</summary>
        [JsonPropertyName("AmountMax")]
        public int AmountMax  { get; set; } = 0;

        /// <summary>堆叠上限（Consume keyword 时生效，0=不可堆叠）</summary>
        [JsonPropertyName("StackMax")]
        public int StackMax { get; set; } = 0;

        /// <summary>灵元消耗（元素名 → 数量）</summary>
        [JsonPropertyName("manaCost")]
        public Dictionary<string, int> ManaCost { get; set; } = new();

        /// <summary>关键词列表（如 Passive、OnHit 等，决定卡牌运行模式）</summary>
        [JsonPropertyName("keywords")]
        public List<string> Keywords { get; set; } = [];

        /// <summary>运行时要求词表合法，配置错误需保留卡牌编号和冲突词。</summary>
        internal static string RequireMainKeyword(string defineId, IEnumerable<string> keywords)
        {
            if (CardSystemKeyword.TryGetMain(keywords, GameDataMgr.Instance.Keywords.Get, out var main, out var error))
                return main;
            throw new InvalidOperationException($"卡 {defineId} {error}");
        }

    }
}
