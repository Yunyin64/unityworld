using System.Text.Json.Serialization;

namespace UnityWorld.Game.Data
{
    /// <summary>制卡费用的一种数量分布，同一行的所有五行配色共用权重和修正分。</summary>
    public sealed class TcaCostDefine : DefineBase
    {
        /// <summary>按降序记录每个指定色的数量，纯通用为空。</summary>
        [JsonRequired]
        public List<int> Specified { get; set; } = [];

        /// <summary>可由任意基础五行支付的数量。</summary>
        [JsonRequired]
        public int Generic { get; set; }

        /// <summary>关闭后不参与枚举、手选和随机抽取。</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>整行相对权重，零权重仍可手选。</summary>
        public float Weight { get; set; } = 1f;

        /// <summary>加在空间分上的修正。空值表示未定价。</summary>
        public double? Score { get; set; }

        /// <summary>一次点亮需要的灵元总数。</summary>
        [JsonIgnore]
        public int Total => checked(Specified.Sum() + Generic);

        internal void Validate(string source, HashSet<string> keys)
        {
            if (Specified == null || Specified.Count > 5 || Generic < 0 || Specified.Any(n => n <= 0) ||
                !Specified.SequenceEqual(Specified.OrderDescending()) || Specified.Sum(n => (long)n) + Generic is <= 0 or > int.MaxValue)
                throw new InvalidDataException($"{source} 指定色应为至多五项降序正整数，通用非负，总量须为正整数。");
            if (!float.IsFinite(Weight) || Weight < 0 || Score is double score && !double.IsFinite(score))
                throw new InvalidDataException($"{source} Weight 须为有限非负数，Score 须为有限数。");
            if (!keys.Add($"{Generic}:{string.Join(",", Specified)}"))
                throw new InvalidDataException($"{source} 费用分布重复。");
        }
    }
}
