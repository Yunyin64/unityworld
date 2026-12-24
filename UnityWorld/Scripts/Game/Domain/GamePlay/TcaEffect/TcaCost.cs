namespace UnityWorld.Game.Domain
{
    /// <summary>工作台实际选中的费用。五行按金木水火土排列，最后一项是通用。</summary>
    public readonly record struct TcaCost(int Jin, int Mu, int Shui, int Huo, int Tu, int Generic)
    {
        private static readonly string[] Keys = ["Jin", "Mu", "Shui", "Huo", "Tu", "None"];

        /// <summary>任一分量为负数时，该费用无法用于制卡。</summary>
        internal bool HasNegativeCount => Jin < 0 || Mu < 0 || Shui < 0 || Huo < 0 || Tu < 0 || Generic < 0;

        /// <summary>从卡牌费用读取，遇到扩展键保留原始输入并报告无法估价。</summary>
        public static TcaCost FromManaCost(IReadOnlyDictionary<string, int> mana)
        {
            foreach (var (key, count) in mana)
            {
                if (!Keys.Contains(key)) throw new InvalidDataException($"六维费用无法估价：{key}。");
                if (count <= 0) throw new InvalidDataException($"费用 {key} 必须是正整数。");
            }
            return new(mana.GetValueOrDefault("Jin"), mana.GetValueOrDefault("Mu"), mana.GetValueOrDefault("Shui"),
                mana.GetValueOrDefault("Huo"), mana.GetValueOrDefault("Tu"), mana.GetValueOrDefault("None"));
        }

        /// <summary>写回定义时只保留正数键，通用写 None。</summary>
        public Dictionary<string, int> ToManaCost()
        {
            int[] counts = [Jin, Mu, Shui, Huo, Tu, Generic];
            if (HasNegativeCount) throw new InvalidDataException("灵元费用不能为负数。");
            var result = new Dictionary<string, int>();
            for (int i = 0; i < counts.Length; i++)
                if (counts[i] > 0) result.Add(Keys[i], counts[i]);
            return result;
        }

        /// <summary>显示具体颜色，区分同一结构的不同变体。</summary>
        public override string ToString()
        {
            if (this == default) return "零费";
            string[] names = ["金", "木", "水", "火", "土", "通用"];
            return string.Join(" ", ToManaCost().Select(pair => $"{pair.Value}{names[Array.IndexOf(Keys, pair.Key)]}"));
        }
    }
}
