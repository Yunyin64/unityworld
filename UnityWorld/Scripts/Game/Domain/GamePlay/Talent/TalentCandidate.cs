using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>一名尚未入世的仙苗。仅冻结身份与禀赋，不创建实体、卡实例或地图成员。</summary>
    public sealed class TalentCandidate
    {
        private static readonly string[] DisplayStats =
        [
            "QiXue", "TiPo", "QiGan", "LingJi", "ShenShi", "WuXing", "MeiLi", "JiYuan",
            "AffinityJin", "AffinityMu", "AffinityShui", "AffinityHuo", "AffinityTu", "HpMax", "MpMax", "SpMax"
        ];

        private readonly string surname;
        private readonly string givenName;
        private readonly string daoTitle;
        private readonly int soulSeed;
        private readonly NpcAppearanceData appearance;
        private readonly int originEra;

        /// <summary>本榜序号，从一开始。招募以候选对象本身校验，旧榜同号无效。</summary>
        public int Id { get; }

        /// <summary>姓与名。</summary>
        public string Name => surname + givenName;

        /// <summary>出生性别。</summary>
        public NpcTypes.Gender Gender { get; }

        /// <summary>开榜时确定的基础形象。</summary>
        public NpcAppearanceData Appearance => appearance.Clone();

        /// <summary>首项为性格，随后是常规分配，末尾为时代加赠。</summary>
        public IReadOnlyList<TraitDefine> Traits { get; }

        /// <summary>随本人入世、独立于天道库存的时代加赠。</summary>
        public IReadOnlyList<TraitDefine> BonusTraits { get; }

        internal IEnumerable<TraitDefine> PoolTraits => Traits.Skip(1).Take(Traits.Count - BonusTraits.Count - 1);

        /// <summary>应用先天修正前的面板，含灵魂决定的五行亲和。</summary>
        public IReadOnlyDictionary<string, float> BaseStats { get; }

        /// <summary>应用修正和公式后的面板。</summary>
        public IReadOnlyDictionary<string, float> Stats { get; }

        internal TalentCandidate(int era, int id, int seed, TraitDefine[] selected, int bonusCount)
        {
            var names = GlyphMgr.Instance.Names;
            originEra = era;
            Id = id;
            Traits = Array.AsReadOnly(selected);
            BonusTraits = Array.AsReadOnly(selected[^bonusCount..]);
            // 各自派生种子，避免性别首抽同时决定命数和五行高低。
            var streams = new Rng(seed);
            soulSeed = streams.Range(1, int.MaxValue);
            int appearanceSeed = streams.Range(1, int.MaxValue);
            var rng = new Rng(streams.Range(1, int.MaxValue));
            string Pick(string[] words, string fallback) => words.Length == 0 ? fallback : words[rng.Range(0, words.Length)];
            Gender = (NpcTypes.Gender)rng.Range(0, 2);
            surname = Pick(names.Surnames, "佚");
            givenName = Pick(Gender == NpcTypes.Gender.Male ? names.MaleFirstNames : names.FemaleFirstNames, "名");
            daoTitle = Pick(names.DaoTitlePrefixes, "无") + Pick(names.DaoTitleSuffixes, "子");

            var soul = new SoulData(soulSeed);
            string rig = NpcAppearanceCatalog.RigFor(NpcTypes.NpcType.Human, Gender, "", appearanceSeed);
            appearance = GameDataMgr.Instance.Appearance.Resolve(rig, null, appearanceSeed);
            appearance.Height = soul.Random(155f, 190f);

            // 临时属性块只读取本世界定义，免去为看榜提前登记 NPC。
            var stats = new StatBlock();
            stats.InitType(nameof(Npc));
            var affinity = new ElementalAffinity(soul);
            stats.SetBase("AffinityJin", affinity.Jin);
            stats.SetBase("AffinityMu", affinity.Mu);
            stats.SetBase("AffinityShui", affinity.Shui);
            stats.SetBase("AffinityHuo", affinity.Huo);
            stats.SetBase("AffinityTu", affinity.Tu);
            var ids = DisplayStats.Concat(selected.SelectMany(item => item.StatModifiers).Select(mod => mod.StatId))
                .Distinct().ToArray();
            BaseStats = ids.ToDictionary(key => key, key => stats.Get(key)).AsReadOnly();
            foreach (var trait in selected) TraitMgr.ApplyModifiers(stats, trait);
            Stats = ids.ToDictionary(key => key, key => stats.Get(key)).AsReadOnly();
        }

        internal SaveModel.CandidateRecord Capture() => new(originEra, Id, surname, givenName, daoTitle,
            soulSeed, Gender, appearance, Traits.Select(trait => trait.ID).ToArray(), BonusTraits.Count,
            new(BaseStats), new(Stats));

        // 直接还原已生成的原始资料，不消耗取名、外观或分配禀赋的随机数。
        internal TalentCandidate(SaveModel.CandidateRecord data)
        {
            originEra = data.Era;
            Id = data.Id;
            surname = data.Surname;
            givenName = data.GivenName;
            daoTitle = data.DaoTitle;
            soulSeed = data.SoulSeed;
            Gender = data.Gender;
            appearance = data.Appearance;
            var selected = data.Traits.Select(TraitDefineMgr.Instance.Get).ToArray();
            Traits = Array.AsReadOnly(selected);
            BonusTraits = Array.AsReadOnly(selected[^data.BonusCount..]);
            BaseStats = data.BaseStats.AsReadOnly();
            Stats = data.Stats.AsReadOnly();
        }

        internal void Imprint(BirthContext context)
        {
            var npc = context.MainNpc;
            npc.Soul = new SoulData(soulSeed) { Guid = npc.Id };
            context.Set("Surname", surname);
            context.Set("GivenName", givenName);
            context.Set("DaoTitle", daoTitle);
            context.Set("Gender", Gender);
            context.Set("Appearance", appearance.Parts.ToDictionary(pair => pair.Key, pair => pair.Value.Address));
            context.Set("InitTraits", Traits.Select(trait => trait.ID).ToArray());
        }
    }
}
