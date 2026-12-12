namespace UnityWorld.Game.Data
{
    /// <summary>时代绑定的人才小池。多代可以引用同一份小池定义。</summary>
    public sealed class TalentPoolDefine : DefineBase
    {
        /// <summary>本代开榜人数。</summary>
        public int Population { get; set; }

        /// <summary>每名仙苗的常规禀赋数量权重，从零条开始，不含性格及加赠。</summary>
        public int[] CountWeights { get; set; } = [];

        /// <summary>扣除红色份额后，白、绿、蓝、紫四档的百分比。</summary>
        public int[] ColorShares { get; set; } = [];

        /// <summary>开榜时等概率抽取其中一个数字作为红色配额。</summary>
        public int[] RedCounts { get; set; } = [];

        /// <summary>同色内选取时，各不同标签命中的倍率。</summary>
        public Dictionary<string, double>? TagWeights { get; set; }

        /// <summary>同色内选取时，主分类命中后与标签连乘的倍率。</summary>
        public Dictionary<string, double>? CategoryWeights { get; set; }

        internal void Validate()
        {
            if (string.IsNullOrWhiteSpace(ID) || Population <= 0 ||
                CountWeights is not { Length: > 0 } || CountWeights.Any(value => value < 0) || CountWeights.Sum() == 0 ||
                ColorShares is not { Length: 4 } || ColorShares.Any(value => value < 0) || ColorShares.Sum() != 100 ||
                RedCounts is not { Length: > 0 } || RedCounts.Any(value => value < 0))
                throw new InvalidDataException($"小池 {ID} 配置错误：检查人数、词条数量权重、四色百分比和红色份数。");
            foreach (var weights in new[] { TagWeights, CategoryWeights })
                if (weights?.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Value <= 0 || !double.IsFinite(pair.Value)) == true)
                    throw new InvalidDataException($"小池 {ID} 的标签或分类倍率必须有名称且为有限正数。");
        }

        // 每个不同标签只乘一次，再叠乘分类。单项和合计都不按策划惯用值封顶。
        internal double WeightMultiplier(TraitDefine trait)
        {
            double multiplier = CategoryWeights?.GetValueOrDefault(trait.Category, 1d) ?? 1d;
            if (TagWeights != null)
                foreach (string tag in trait.Tags.Distinct(StringComparer.Ordinal))
                    multiplier *= TagWeights.GetValueOrDefault(tag, 1d);
            if (!double.IsFinite(multiplier) || multiplier <= 0)
                throw new InvalidDataException($"小池 {ID} 的 {trait.ID} 组合倍率超出数值范围。");
            return multiplier;
        }
    }
}
