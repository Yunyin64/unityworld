using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>一批制卡使用的费用结构及其具体配色索引。</summary>
    public sealed class TcaCostCatalog
    {
        private readonly Dictionary<TcaCost, TcaCostDefine> rows = [];
        private readonly Dictionary<string, TcaCost[]> colors = [];

        /// <summary>按稳定 ID 排列的已启用结构，含零权重和未定价行。</summary>
        public IReadOnlyList<TcaCostDefine> Patterns { get; }

        internal TcaCostCatalog(TcaCostDefineMgr definitions)
        {
            Patterns = definitions.GetAll().Where(row => row.Enabled).OrderBy(row => row.ID, StringComparer.Ordinal).ToArray();
            foreach (var row in Patterns)
            {
                var variants = Expand(row);
                foreach (var cost in variants) rows.Add(cost, row);
                colors.Add(row.ID, variants);
            }
        }

        /// <summary>按总费和通用量生成不重复的整数分拆，输出初始试验表。</summary>
        public static IEnumerable<TcaCostDefine> GeneratePatterns(int total)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(total, 1);
            var parts = new List<int>(5);
            for (int generic = total; generic >= 0; generic--)
                foreach (var row in Split(total - generic, total - generic, generic)) yield return row;

            IEnumerable<TcaCostDefine> Split(int left, int max, int generic)
            {
                if (left == 0)
                {
                    // 初始修正只按总量试算，指定颜色的难度留给试战校准。
                    yield return new TcaCostDefine
                    {
                        ID = $"cost_{total}{string.Concat(parts.Select(n => $"_{n}"))}_g{generic}",
                        Specified = [.. parts], Generic = generic, Score = total - 1,
                        Enabled = total < 4 || parts.Count <= 2
                    };
                    yield break;
                }
                if (parts.Count == 5) yield break;
                for (int n = Math.Min(left, max); n > 0; n--)
                {
                    parts.Add(n);
                    foreach (var row in Split(left - n, n, generic)) yield return row;
                    parts.RemoveAt(parts.Count - 1);
                }
            }
        }

        private static TcaCost[] Expand(TcaCostDefine row)
        {
            var result = new List<TcaCost>();
            var counts = new int[5];
            Assign(0, 0);
            return result.OrderBy(c => (c.Jin, c.Mu, c.Shui, c.Huo, c.Tu)).ToArray();

            void Assign(int index, int start)
            {
                if (index == row.Specified.Count)
                {
                    result.Add(new(counts[0], counts[1], counts[2], counts[3], counts[4], row.Generic));
                    return;
                }
                for (int i = start; i < 5; i++)
                {
                    if (counts[i] != 0) continue;
                    counts[i] = row.Specified[index];
                    // 数量相同只从后面的颜色里选，避免金火与火金重复。
                    Assign(index + 1, row.Specified.ElementAtOrDefault(index + 1) == counts[i] ? i + 1 : 0);
                    counts[i] = 0;
                }
            }
        }

        /// <summary>读取指定结构下的具体费用，不依赖分数和权重。</summary>
        public IReadOnlyList<TcaCost> EnumerateCosts(string id) => colors.TryGetValue(id, out var values) ? values : [];

        internal TcaCostDefine? FindEnabled(TcaCost cost) =>
            rows.TryGetValue(cost, out var row) && row.Enabled ? row : null;

        /// <summary>由具体费用查回已启用的行。</summary>
        public TcaCostDefine Find(TcaCost cost) => FindEnabled(cost)
            ?? throw new InvalidDataException($"费用 {cost} 未配置或已停用。");

        /// <summary>取得修正分，缺分不得作为零分。</summary>
        public double GetScore(TcaCost cost)
        {
            var row = Find(cost);
            return row.Score ?? throw new InvalidDataException($"费用 {row.ID} 缺少 Score。");
        }
    }
}
