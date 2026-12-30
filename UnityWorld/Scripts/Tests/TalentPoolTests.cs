using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace UnityWorld.Tests
{
    /// <summary>使用正式世界、实际词库和出生入口，复查跨代库存与招募前后的一致性。</summary>
    public static class TalentPoolTests
    {
        private static readonly string[] Primary = ["QiXue", "TiPo", "QiGan", "LingJi", "ShenShi", "WuXing", "MeiLi", "JiYuan"];

        /// <summary>逐条验证先天词库，按固定种子运行完整时代轮次和招募回归。</summary>
        public static void Run()
        {
            LogMgr.MinLevel = LogLevel.Error;
            VerifyWorldCountConfig();
            VerifyBonusWorld();
            VerifyWorldTraits();
            var sample = new List<TalentCandidate>();
            string initial = "";
            foreach (int seed in new[] { 12345, 1212, 97031, 12345 })
            {
                try
                {
                    WorldMgr.Initialize(seed);
                    if (initial == "") VerifyCatalog();
                    WorldMgr.Start();
                    var pool = TalentMgr.Instance;
                    var roster = pool.Candidates;
                    Check(NpcMgr.Instance.GetAll().Count() == 0, "看榜创建了世界角色");
                    string signature = string.Join("|", roster.Select(p =>
                        $"{p.Name}/{p.Gender}/{string.Join(",", p.Traits.Select(t => t.ID))}/{string.Join(",", p.Stats.Values)}/" +
                        string.Join(",", p.Appearance.Parts.Values.Select(part => part.Address))));
                    if (seed == 12345 && initial.Length > 0)
                    {
                        Check(initial == signature, "重开同种子世界无法复现首榜");
                        RecruitEntireRoster(pool);
                        break;
                    }
                    if (seed == 12345) initial = signature;
                    Check(pool.Era == 1, "首代编号");
                    var eras = EraDefineMgr.Instance.GetAll().OrderBy(item => item.Order).ToArray();
                    for (int era = 1; era <= eras.Length; era++)
                    {
                        var eraMgr = EraMgr.Instance;
                        Check(eraMgr.Era == era && eraMgr.Current.ID == eras[era - 1].ID &&
                            pool.Era == era && pool.PoolId == eraMgr.Current.PoolId && pool.EraName == eraMgr.Current.DisplayName,
                            "时代与小池绑定错误");
                        var people = pool.Candidates.ToArray();
                        Check(people.Length == TalentPoolDefineMgr.Instance.Get(pool.PoolId).Population, "小池人口与定义不符");
                        Audit(pool);
                        Check(pool.Stock.All(t => t.Pending == t.Allocated), "小池初始分配与开榜不符");
                        foreach (var (id, count) in eraMgr.Current.BonusTraits)
                        {
                            var item = pool.BonusStock.Single(t => t.Trait.ID == id);
                            Check(item.Requested == count && item.Pending == item.Allocated, $"开榜加赠份数错误 {id}");
                            Console.WriteLine($"  {item.Trait.DisplayName} 加赠 {item.Allocated}/{count} 份");
                        }
                        sample.AddRange(people);
                        Summarize(pool, people);
                        if (era == 1) FailedBirth(pool, people.First(p => p.Traits.Any(t => t.Cards.Count > 0)));
                        var selected = pool.Candidates.FirstOrDefault(HasRed) ?? pool.Candidates.First();
                        var actor = Recruit(pool, selected);
                        Check(pool.Recruit(selected) == null, "重复招募");
                        var ordinary = Recruit(pool, pool.Candidates.First(p => !HasRed(p)));
                        foreach (var unique in selected.Traits.Where(t => t.WorldCount == 1 && !selected.BonusTraits.Contains(t)))
                            Check(!NpcMgr.Instance.TraitSystem.AddTrait(ordinary, unique.ID), "手动授予复制了唯一份额");
                        Audit(pool);
                        if (era == eras.Length) break;
                        var stale = pool.Candidates.First();
                        AdvanceEra(pool);
                        Check(pool.Recruit(stale) == null, "旧榜仙苗仍可招募");
                        Check(pool.Recruits.Contains(actor) && PlaneMgr.Instance.MainPlane.ContainsNpc(actor.Id), "换代丢失角色");
                    }
                    foreach (var npc in pool.Recruits) NpcMgr.Instance.Remove(npc.Id);
                    Check(pool.Stock.All(item => item.Recruited == 0) && pool.BonusStock.All(item => item.Recruited == 0),
                        "注销人物未释放库存");
                }
                finally { WorldMgr.End(); }
            }
            var traits = sample.SelectMany(person => person.Traits.Skip(1)).ToArray();
            var roots = sample.Where(p => p.Traits.Any(t => t.Category == "spirit_root")).ToArray();
            var physiques = sample.Where(p => p.Traits.Any(t => t.Category == "physique")).ToArray();
            var both = roots.Intersect(physiques).ToArray();
            Check(both.Length > 0, "多代名册没有同时拥有灵根与体质的仙苗");
            Console.WriteLine($"GROUPS_OK roots={roots.Length} physiques={physiques.Length} both={both.Length} " +
                $"例 {both[0].Name} {string.Join(" · ", both[0].Traits.Select(t => t.DisplayName))}");
            Console.WriteLine($"全样本 {sample.Count} 人 | {SummarizePenalties(sample)}");
            var means = sample.GroupBy(p => p.Gender).Select(g => g.Average(p => p.BaseStats["AffinityHuo"])).ToArray();
            Check(means.Length == 2 && Math.Abs(means[0] - means[1]) < 10, "性别与命数共用了随机序列");
            Console.WriteLine($"两组火亲和均值 {means[0]:F2} / {means[1]:F2}");
            Console.WriteLine("属性范围 " + string.Join(" ", Primary.Select(k =>
                $"{k}={sample.Min(p => p.Stats[k])}~{sample.Max(p => p.Stats[k])}")));
            Console.WriteLine("词条分类 " + string.Join(" ", traits.GroupBy(t => t.Category).Select(g => $"{g.Key}={g.Count()}")));
            Console.WriteLine("词条频次 " + string.Join(" ", traits.GroupBy(t => t.ID).OrderByDescending(group => group.Count())
                .Select(group => $"{group.First().DisplayName}×{group.Count()}")));
            Console.WriteLine($"TALENT_OK samples={sample.Count} distinct={traits.Select(t => t.ID).Distinct().Count()}");
        }

        private static void VerifyWorldTraits()
        {
            try
            {
                WorldMgr.Initialize(12345);
                const string insight = "talent_insight_p1", gift = "gift_seed";
                var pool = TalentMgr.Instance;
                foreach (var trait in TraitDefineMgr.Instance.GetAll())
                    trait.WorldCount = trait.ID is insight or gift ? 5 : 0;
                var settings = TalentPoolDefineMgr.Instance.Get(pool.PoolId);
                settings.Population = 2;
                settings.CountWeights = [0, 1];
                settings.ColorShares = [100, 0, 0, 0];
                settings.RedCounts = [0];
                EraMgr.Instance.Current.BonusTraits = new() { [gift] = 2 };
                pool.Init();
                WorldMgr.Start();

                var candidates = pool.Candidates.ToArray();
                var bonus = pool.BonusStock.ToArray();
                var owner = NpcMgr.Instance.Birth(new BirthContext());
                Check(NpcMgr.Instance.TraitSystem.AddTrait(owner, insight), "已有修士取得一份聪慧");
                // 绿色候选只有附卡禀赋。创世应降至白色，并扣除两份预留及一份已持有的聪慧。
                settings.ColorShares = [0, 100, 0, 0];
                var batch = pool.DrawWorldTraits(6, new Rng(42));
                Check(batch.Length == 6 && batch.All(ids =>
                    ids.Count(id => TraitDefineMgr.Instance.Get(id).Category == "personality") == 1 &&
                    ids.All(id => TraitDefineMgr.Instance.Get(id).Cards.Count == 0)) &&
                    batch.Count(ids => ids.Contains(insight)) == 2, "创世重复性格、抽出附卡或未按可用份额分配");
                foreach (var traits in batch)
                {
                    var context = new BirthContext();
                    context.Set("InitTraits", traits);
                    NpcMgr.Instance.Birth(context);
                }
                Check(pool.Stock.Single(t => t.Trait.ID == insight) is { Available: 0, Pending: 2, Recruited: 3 } &&
                    candidates.SequenceEqual(pool.Candidates) && bonus.SequenceEqual(pool.BonusStock) &&
                    pool.Recruits.Count == 0, "创世改变了名册、加赠、库存或招募记录");
                Recruit(pool, candidates[0]);
                Audit(pool);
            }
            finally { WorldMgr.End(); }
        }

        // 直接核对倍率，避免把三组随机样本的命中比例当成权重规则。
        private static void VerifyWeights(Npc npc, TraitDefine[] definitions)
        {
            static TalentPoolDefine TestPool(double water = 2, double physique = 1.5) => new()
            {
                ID = "weights", DisplayName = "倍率测试", Population = 1,
                CountWeights = [0, 1], ColorShares = [100, 0, 0, 0], RedCounts = [0],
                TagWeights = new() { ["Sword"] = 2, ["Water"] = water },
                CategoryWeights = new() { ["physique"] = physique }
            };
            var test = TestPool();
            test.Validate();
            var trait = new TraitDefine { Tags = ["Sword", "Water", "Sword", "unused"] };
            Check(test.WeightMultiplier(trait) == 4, "不同标签应相乘，重复标签只算一次");
            trait.Category = "physique";
            Check(test.WeightMultiplier(trait) == 6, "分类未与标签叠乘");
            Check(TestPool(water: 1.5).WeightMultiplier(trait) == 4.5, "小数标签倍率未生效");
            Check(TestPool(physique: 3).WeightMultiplier(trait) == 12, "倍率被截断");
            foreach (double invalid in new[] { 0, -1, double.NaN, double.PositiveInfinity })
            {
                RejectData(TestPool(physique: invalid).Validate, "接受了无效分类倍率");
                RejectData(TestPool(water: invalid).Validate, "接受了无效标签倍率");
            }

            // 同名玩法标记可由 NPC 查询，但不参与抽取。
            var ordinary = definitions.First(t => t.Category == "single_stat" && t.Tags.Count == 0);
            var original = ordinary.Flags;
            try
            {
                ordinary.Flags = ["Sword"];
                Check(NpcMgr.Instance.TraitSystem.AddTrait(npc, ordinary.ID) && npc.HasTraitFlag("Sword") &&
                    test.WeightMultiplier(ordinary) == 1, "玩法标记与抽取标签混用");
            }
            finally
            {
                NpcMgr.Instance.TraitSystem.RemoveTrait(npc, ordinary.ID);
                ordinary.Flags = original;
            }
            Console.WriteLine("TALENT_WEIGHTS_OK tags=4 withCategory=6 uncapped=12");
        }

        // 占完百炼剑体的常规份额，并让重剑退出大池，验证脚本和名册都不会借用另一来源的份额。
        private static void VerifyBonusWorld()
        {
            try
            {
                WorldMgr.Initialize(12345);
                var pool = TalentMgr.Instance;
                var system = NpcMgr.Instance.TraitSystem;
                var body = TraitDefineMgr.Instance.Get("body_forge");
                var sword = TraitDefineMgr.Instance.Get("gift_shovel");
                body.WorldCount = 1;
                sword.WorldCount = 0;
                // 只改本次独立世界的内存定义。把剑道盛世提前，十名仙苗只接收加赠。
                var first = EraMgr.Instance.Current;
                var era = EraDefineMgr.Instance.Get("era_sword");
                (first.Order, era.Order) = (era.Order, first.Order);
                EraMgr.Instance.Init();
                var settings = TalentPoolDefineMgr.Instance.Get(era.PoolId);
                settings.Population = 10;
                settings.CountWeights = [1];
                foreach (var (id, count) in new[] { ("unknown_bonus", 1), (body.ID, 0), ("calm", 1) })
                {
                    era.BonusTraits = new() { [id] = count };
                    RejectData(pool.Init, $"接受了无效加赠 {id} × {count}");
                }
                era.BonusTraits = new() { [body.ID] = 5, [sword.ID] = 10, ["talent_insight_p1"] = 11, ["talent_insight_p2"] = 1 };
                pool.Init();
                var regular = PlaneMgr.Instance.MainPlane.Spawn(new BirthContext());
                var other = PlaneMgr.Instance.MainPlane.Spawn(new BirthContext());
                Check(system.AddTrait(regular, body.ID) && !pool.IsBonus(regular, body), "常规授予来源错误");
                WorldMgr.Start();
                var bonuses = pool.BonusStock;
                Check(pool.Candidates.Count(p => p.BonusTraits.Contains(body)) == 5 &&
                    pool.Candidates.Count(p => p.BonusTraits.Contains(sword)) == 10 &&
                    bonuses.All(t => t.Pending == t.Allocated) && bonuses.Single(t => t.Requested == 11).Allocated == 10,
                    "加赠未按人数和份数分配");
                Check(bonuses.Single(t => t.Trait.ID == "talent_insight_p2").Allocated == 0, "后发加赠绕过了互斥");
                var stock = pool.Stock.Single(t => t.Trait == body);
                Check(stock.Total == 1 && stock.Recruited == 1 && stock.Available == 0 &&
                    pool.Stock.All(t => t.Trait != sword), "额外投放改写了大池");
                Check(!system.AddTrait(other, body.ID) && system.AddTrait(other, sword.ID) &&
                    system.AddTrait(regular, sword.ID) && !pool.IsBonus(other, sword) && !pool.IsBonus(regular, sword),
                    "普通授予应遵守正库存，但不限制零库存词条或占用加赠");
                Audit(pool);
                var gifted = FailedBirth(pool, pool.Candidates.First(p => p.BonusTraits.Contains(body)));
                var carrier = Recruit(pool, pool.Candidates.First(p => p.BonusTraits.Contains(sword) && !p.BonusTraits.Contains(body)));
                Check(pool.Stock.Single(t => t.Trait == body) == stock && pool.IsBonus(gifted, body) &&
                    pool.IsBonus(carrier, sword), "加赠入世污染常规库存或丢失来源");
                Audit(pool);
                AdvanceEra(pool);
                Check(pool.Era == 2 && EraMgr.Instance.Current.ID != era.ID && pool.BonusStock.All(t =>
                    t.Requested == 0 && t.Allocated == 0 && t.Pending == 0), "往期未招募的加赠未失效");
                Check(pool.IsBonus(gifted, body) && pool.IsBonus(carrier, sword) &&
                    pool.BonusStock.Single(t => t.Trait == body).Recruited == 1, "换代丢失在世加赠");
                Check(system.RemoveTrait(gifted, body.ID) && !pool.IsBonus(gifted, body) &&
                    !system.AddTrait(gifted, body.ID), "撤销加赠后错误释放了常规名额");
                Check(system.RemoveTrait(regular, body.ID) && system.AddTrait(gifted, body.ID) &&
                    !pool.IsBonus(gifted, body), "同一人重新取得常规特质后仍沿用旧来源");
                NpcMgr.Instance.Remove(carrier.Id);
                NpcMgr.Instance.Remove(gifted.Id);
                Check(pool.BonusStock.Count == 0 && pool.Stock.Single(t => t.Trait == body).Available == 1 &&
                    body.WorldCount == 1 && sword.WorldCount == 0, "注销后加赠或常规库存未正确清理");
                Audit(pool);
                int cycle = EraDefineMgr.Instance.GetAll().Count();
                while (pool.Era <= cycle) AdvanceEra(pool);
                Check(EraMgr.Instance.Current.ID == era.ID && pool.BonusStock.Single(t => t.Trait == body).Pending == 5,
                    "时代配置循环后未重新投放");
                Console.WriteLine("ERA_BONUS_OK body_forge=5 gift_shovel=10 overQuota=10/11 ordinaryLimit=1 unpooledGrants=2");
            }
            finally { WorldMgr.End(); }
        }

        // 在正式世界初始化前使用独立文件，走真实加载器，避免非法数量让整份文件被跳过。
        private static void VerifyWorldCountConfig()
        {
            string file = Path.GetTempFileName();
            try
            {
                var catalog = new TraitDefineMgr(file);
                File.WriteAllText(file, """
                    [
                        {"id":"outside"},
                        {"id":"display","WorldCount":0,"Numbers":{"Rarity":5}},
                        {"id":"two","WorldCount":2,"Numbers":{"Rarity":5}}
                    ]
                    """);
                catalog.Load();
                Check(catalog.Get("outside").WorldCount == 0 && catalog.Get("display").WorldCount == 0 &&
                    catalog.Get("two").WorldCount == 2, "颜色影响了库存数量");
                string[] invalid =
                [
                    """{"id":"negative","WorldCount":-1,"Numbers":{"Rarity":2}}""",
                    """{"id":"fraction","WorldCount":1.5,"Numbers":{"Rarity":2}}""",
                    """{"id":"missing","WorldCount":2}""",
                    """{"id":"low","WorldCount":1,"Numbers":{"Rarity":0}}""",
                    """{"id":"high","WorldCount":1,"Numbers":{"Rarity":6}}""",
                    """{"id":"fractionalRarity","WorldCount":1,"Numbers":{"Rarity":2.5}}""",
                    """{"id":"nested","Numbers":{"WorldCount":1,"Rarity":3}}""",
                    """{"id":"duplicate","WorldCount":2,"Numbers":{"WorldCount":1,"Rarity":3}}"""
                ];
                foreach (string row in invalid)
                {
                    File.WriteAllText(file, $"[{row}]");
                    try { catalog.Load(); }
                    catch (InvalidDataException) { continue; }
                    catch (InvalidOperationException ex) when (ex.InnerException is System.Text.Json.JsonException) { continue; }
                    throw new InvalidOperationException($"错误的库存配置未被拦截 {row}");
                }
                Console.WriteLine($"WORLD_COUNT_CONFIG_OK invalid={invalid.Length}");
            }
            finally { File.Delete(file); }
        }

        // 在首榜预留库存之前逐条实装，保证低概率红色词条也能验到。
        private static void VerifyCatalog()
        {
            var system = NpcMgr.Instance.TraitSystem;
            var definitions = TraitDefineMgr.Instance.GetAll().Where(t => t.WorldCount > 0).ToArray();
            VerifyBasicStats(definitions);
            // 单条效果测试固定无冲突的性格，避免随机抽到“诚实”时无法授予“顺手牵羊”。
            Npc Spawn()
            {
                var context = new BirthContext();
                context.Set("InitTraits", new[] { "calm" });
                return PlaneMgr.Instance.MainPlane.Spawn(context);
            }
            var npc = Spawn();
            var other = Spawn();
            VerifyWeights(npc, definitions);
            // 撤销某个词条时只回收该词条实际授予的实例，原持卡必须逐张保留。
            var originalCards = npc.GetAllCardIds().ToArray();
            foreach (var trait in definitions)
            {
                var before = trait.StatModifiers.ToDictionary(mod => mod.StatId, mod => npc.Stats.Get(mod.StatId));
                Check(system.AddTrait(npc, trait.ID), $"授予失败 {trait.ID}");
                if (trait.WorldCount == 1) Check(!system.AddTrait(other, trait.ID), "同种唯一特质重复授予");
                var cards = npc.GetAllCards().Where(card => !originalCards.Contains(card.Id)).ToArray();
                Check(cards.Select(c => c.DefineId).Order().SequenceEqual(trait.Cards.Order()), $"附卡错误 {trait.ID}");
                foreach (var card in cards) Check(NpcSystemCard.ValidateCard(card).Success, $"附卡 {card.DefineId} 校验通过");
                Check(cards.Length != 0 || before.Any(pair => npc.Stats.Get(pair.Key) != pair.Value),
                    $"无实际效果 {trait.ID}");
                Check(system.RemoveTrait(npc, trait.ID) && npc.GetAllCardIds().SequenceEqual(originalCards) &&
                    before.All(pair => npc.Stats.Get(pair.Key) == pair.Value), $"撤销失败 {trait.ID}");
            }
            VerifyCountedGrants(npc, other, definitions.First(t => t.Numbers["Rarity"] == 5));
            VerifyConflicts(npc, definitions);
            NpcMgr.Instance.Remove(npc.Id);
            NpcMgr.Instance.Remove(other.Id);
            // 普通词条也能限量。即使整份正式词库都配了多份，仍能验证单份登记。
            var ordinary = definitions.First(t => t.Numbers["Rarity"] < 5 && t.Category == "single_stat");
            int original = ordinary.WorldCount;
            try
            {
                ordinary.WorldCount = 1;
                VerifyRegistration(ordinary);
            }
            finally { ordinary.WorldCount = original; }
            Console.WriteLine($"WORLD_COUNT_SINGLE_OK trait={ordinary.ID} rarity={ordinary.Numbers["Rarity"]} restored={ordinary.WorldCount}");
            Console.WriteLine($"CATALOG_OK entries={definitions.Length} cards={definitions.Sum(t => t.Cards.Count)}");
        }

        private static void VerifyCountedGrants(Npc first, Npc second, TraitDefine red)
        {
            // 临时把红色词条设为两份。用三名真实世界角色隔离同一人不能重复持有的规则。
            var third = PlaneMgr.Instance.MainPlane.Spawn(new BirthContext());
            var system = NpcMgr.Instance.TraitSystem;
            int original = red.WorldCount;
            try
            {
                red.WorldCount = 2;
                Check(system.AddTrait(first, red.ID) && system.AddTrait(second, red.ID) &&
                    !system.AddTrait(third, red.ID) && !third.HasTrait(red.ID) && system.CountHeld(red.ID) == 2,
                    "红色词条没有按配置的两份库存授予");
                Check(system.RemoveTrait(first, red.ID) && system.AddTrait(third, red.ID) && system.CountHeld(red.ID) == 2,
                    "释放一份后未能重新授予");
                Console.WriteLine($"WORLD_COUNT_GRANT_OK trait={red.ID} granted=2 rejected=1 regranted=1");
            }
            finally
            {
                red.WorldCount = original;
                system.RemoveTrait(first, red.ID);
                system.RemoveTrait(second, red.ID);
                NpcMgr.Instance.Remove(third.Id);
            }
        }

        private static void VerifyBasicStats(TraitDefine[] definitions)
        {
            // 以完整的平值修正组合匹配，不能拿附卡或另带其他属性的复合词条补缺。
            static string Key(params (string Stat, float Value)[] changes) => string.Join(" ",
                changes.OrderBy(change => change.Stat, StringComparer.Ordinal).Select(change => $"{change.Stat}={change.Value}"));
            // 分类标签只参与抽取；真正的玩法标记会改变持有效果，不能混入纯属性样本。
            var actual = definitions.Where(t => t.Type == nameof(Npc) && t.Cards.Count == 0 &&
                t.Appearance.Count == 0 && t.Inheritance == null && t.PersonalityPoints.Count == 0 &&
                t.Opinion.Count == 0 && t.Compatibility.Count == 0 &&
                t.Flags.Count == 0 &&
                t.Numbers.Keys.All(k => k == "Rarity") &&
                t.StatModifiers.All(m => string.Equals(m.Type, "flat", StringComparison.OrdinalIgnoreCase)))
                .ToLookup(t => Key(t.StatModifiers.Select(m => (m.StatId, m.Value)).ToArray()), t => t.ID);

            var singles = new HashSet<string>();
            var gains = new HashSet<string>();
            var losses = new HashSet<string>();
            var mixed = new HashSet<string>();
            var mirrored = new HashSet<string>();
            foreach (var left in Primary)
            {
                foreach (int value in new[] { -3, -2, -1, 1, 2, 3 }) singles.Add(Key((left, value)));
                foreach (var right in Primary)
                {
                    // 双增、双减的属性顺序无关。双面组合有方向，正反两张表的对角线分别复用单项 +1 和 -1。
                    if (left != right)
                    {
                        gains.Add(Key((left, 1), (right, 1)));
                        losses.Add(Key((left, -1), (right, -1)));
                    }
                    mixed.Add(left == right ? Key((left, 1)) : Key((left, 2), (right, -1)));
                    mirrored.Add(left == right ? Key((left, -1)) : Key((left, -2), (right, 1)));
                }
            }
            int reused = mixed.Intersect(singles).Count();
            int mirroredReused = mirrored.Intersect(singles).Count();
            var expected = singles.Union(gains).Union(losses).Union(mixed).Union(mirrored).ToArray();
            var missing = expected.Where(key => !actual.Contains(key)).ToArray();
            var duplicates = expected.Where(key => actual[key].Count() > 1)
                .Select(key => $"{key} ({string.Join(",", actual[key])})").ToArray();
            Check(expected.Length == 216 && reused == 8 && mirroredReused == 8 && missing.Length == 0 && duplicates.Length == 0,
                $"纯基础属性缺少 {missing.Length} 组 {string.Join("、", missing)}，重复 {duplicates.Length} 组 {string.Join("、", duplicates)}");
            Console.WriteLine($"BASIC_STATS_OK single={singles.Count} doublePositive={gains.Count} doubleNegative={losses.Count} " +
                $"mixed={mixed.Count - reused} mirrored={mirrored.Count - mirroredReused} " +
                $"diagonalReused={reused + mirroredReused} distinct={expected.Length}");
        }

        private static void VerifyConflicts(Npc npc, TraitDefine[] definitions)
        {
            var system = NpcMgr.Instance.TraitSystem;
            var roots = definitions.Where(t => t.Category == "spirit_root").ToArray();
            var bodies = definitions.Where(t => t.Category == "physique").ToArray();
            foreach (var group in new[] { roots, bodies })
                Check(group.Length > 1 && !string.IsNullOrWhiteSpace(group[0].ExclusiveGroup) &&
                    group.All(t => t.ExclusiveGroup == group[0].ExclusiveGroup), "灵根或体质缺少完整互斥组");
            var body = bodies.First(t => !TraitMgr.Conflicts(roots[0], t));
            Check(system.AddTrait(npc, roots[0].ID) && !system.AddTrait(npc, roots[1].ID) &&
                npc.HasTrait(roots[0].ID) && !npc.HasTrait(roots[1].ID), "普通角色可以持有两种灵根");
            Check(system.AddTrait(npc, body.ID) && !system.AddTrait(npc, bodies.First(t => t != body).ID) &&
                npc.HasTrait(roots[0].ID) && npc.HasTrait(body.ID), "灵根与体质共存或体质互斥失败");
            Check(system.RemoveTrait(npc, roots[0].ID) && system.RemoveTrait(npc, body.ID), "互斥组撤销失败");

            // 取一对只在单边配置了冲突的跨分类特质，两个授予顺序都要拦住。
            var (first, second) = definitions.SelectMany(left => left.Conflicts.Select(id =>
                (Left: left, Right: TraitDefineMgr.Instance.Get(id)))).First(pair =>
                pair.Left.Category != pair.Right.Category && pair.Right.Category != "personality" &&
                string.IsNullOrWhiteSpace(pair.Left.ExclusiveGroup) && !pair.Right.Conflicts.Contains(pair.Left.ID));
            Check(system.AddTrait(npc, first.ID) && !system.AddTrait(npc, second.ID) && system.RemoveTrait(npc, first.ID) &&
                system.AddTrait(npc, second.ID) && !system.AddTrait(npc, first.ID), "单边配置的跨分类冲突失效");
        }

        private static void VerifyRegistration(TraitDefine unique)
        {
            // 两人均在有库存时完成试装，只有先登记入世的人可以用掉唯一名额。
            var manager = NpcMgr.Instance;
            DomainMgrBase<Npc> registry = manager;
            var template = new NpcDefine { ID = "talent-registration", InitialTraits = [unique.ID] };
            var invalidBirth = new BirthContext { AssemblySource = NpcAssemblySource.Template };
            Check(manager.Birth(invalidBirth) == null && invalidBirth.MainNpc == null &&
                manager.AssembleGenerated(template, NpcAssemblySource.Template) == null,
                "模板不能从出生或随机装配入口绕过正式装配");
            var first = manager.AssembleGenerated(template);
            var second = manager.AssembleGenerated(template);
            Check(manager.TraitSystem.CountHeld(unique.ID) == 0, "临时角色占用天道库存");
            Check(!manager.Add(first.Id, second) && manager.Count == 0, "实例编号与登记编号不符仍可接入");
            Check(manager.Add(first.Id, first) && registry.Add(first.Id, first), "同一角色应可重复确认登记");
            Check(!registry.Add(second.Id, second), "临时装配绕过唯一名额");
            Check(manager.GetById(first.Id) == first && manager.GetById(second.Id) == null &&
                manager.TraitSystem.CountHeld(unique.ID) == 1, "重复登记或接入失败后库存不符");
            manager.Remove(first.Id);
            Check(!manager.Add(first.Id, first), "已注销的角色可重新入世");
            Check(registry.Add(second.Id, second), "释放份额后临时装配无法重新登记");
            Check(manager.TraitSystem.CountHeld(unique.ID) == 1, "释放份额后重试登记失败");
            manager.Remove(second.Id);

            var incomplete = manager.AssembleGenerated(template);
            manager.BioSystem.Unregister(incomplete.Id);
            Check(!manager.Add(incomplete.Id, incomplete), "缺少生理数据仍可登记");
            manager.Remove(incomplete.Id);
            var shell = new Npc(manager.Soul.NewId());
            Check(!registry.Add(shell.Id, shell), "未装配的角色仍可登记");
            manager.BioSystem.OnEntityBorn(new BirthContext { MainNpc = shell });
            Check(!registry.Add(shell.Id, shell), "缺少特质表仍可登记");
            manager.Remove(shell.Id);
            Check(manager.Count == 0 && manager.TraitSystem.CountHeld(unique.ID) == 0, "入世校验残留角色或库存");
        }

        private static void AdvanceEra(TalentMgr pool)
        {
            var manager = EraMgr.Instance;
            int era = manager.Era;
            var changes = new List<int>();
            manager.EraChanged += changes.Add;
            try
            {
                for (int remaining = 10 * WorldDate.WeeksPerYear; remaining > 0; remaining--)
                {
                    Check(manager.WeeksUntilNextEra == remaining && pool.Era == era && changes.Count == 0, "提前换代");
                    var step = WorldMgr.AdvanceWeek();
                    Check(step.After.ElapsedWeeks == step.Before.ElapsedWeeks + 1 && step.After == WorldTime.CurrentDate,
                        "换代按完整世界周逐次推进");
                }
            }
            finally { manager.EraChanged -= changes.Add; }
            Check(changes.SequenceEqual([era + 1]) && pool.Era == era + 1 && manager.Era == pool.Era,
                "满十年应恰好通知一次并切换名册");
        }

        private static void RecruitEntireRoster(TalentMgr pool)
        {
            var roster = pool.Candidates.ToArray();
            var actors = roster.Select(person => Recruit(pool, person)).ToArray();
            Check(pool.Candidates.Count == 0 && pool.Recruits.Count == roster.Length, "招完后空榜被补满或人数有误");
            foreach (var person in roster) Check(pool.Recruit(person) == null, "空榜可以复招");
            var held = pool.Stock.ToArray();
            Check(held.All(t => t.Pending == 0 && t.Allocated == t.Recruited), "招完后预留份额没有全部转交角色");
            Audit(pool);
            AdvanceEra(pool);
            int expected = TalentPoolDefineMgr.Instance.Get(EraMgr.Instance.Current.PoolId).Population;
            Check(pool.Candidates.Count == expected, "空榜换代后名册与小池不符");
            Check(pool.Recruit(roster[0]) == null, "新榜同号允许复招旧人");
            Check(pool.Recruits.SequenceEqual(actors) && actors.All(npc => PlaneMgr.Instance.MainPlane.ContainsNpc(npc.Id)),
                "空榜换代后已招募角色丢失");
            Check(pool.Stock.All(t => t.Pending == t.Allocated) &&
                pool.Stock.Select(t => t.Recruited).SequenceEqual(held.Select(t => t.Recruited)), "空榜换代后库存错误");
            Audit(pool);
            Console.WriteLine($"FULL_ROSTER_OK recruited={actors.Length} held={held.Sum(t => t.Recruited)} next={pool.Candidates.Count}");
        }

        private static bool HasRed(TalentCandidate person) => person.Traits.Any(t => t.Numbers.GetValueOrDefault("Rarity") == 5);

        // 每人每项最多计一次。纯负面指无附卡且只减不加，任意减益还包括双面及附卡代价。
        private static string SummarizePenalties(IReadOnlyCollection<TalentCandidate> people)
        {
            static bool HasPenalty(TraitDefine trait) => trait.StatModifiers.Any(m => m.Value < 0);
            int pure = people.Count(p => p.Traits.Skip(1).Any(t => t.Cards.Count == 0 &&
                HasPenalty(t) && t.StatModifiers.All(m => m.Value <= 0)));
            int any = people.Count(p => p.Traits.Skip(1).Any(HasPenalty));
            return $"含纯负面 {pure}人 ({(double)pure / people.Count:P1}) 含任意减益 {any}人 ({(double)any / people.Count:P1})";
        }

        private static void Summarize(TalentMgr pool, TalentCandidate[] people)
        {
            var traits = people.SelectMany(p => p.Traits.Skip(1)).ToArray();
            int water = traits.Count(t => t.Tags.Contains("Water"));
            int sword = traits.Count(t => t.Tags.Contains("Sword"));
            if (pool.PoolId == "decline") Check(!people.Any(HasRed), "末法小池投放了红色词条");
            int negative = traits.Count(t => t.StatModifiers.Any(m => m.Value < 0));
            int mixed = traits.Count(t => t.StatModifiers.Any(m => m.Value > 0) && t.StatModifiers.Any(m => m.Value < 0));
            string Histogram(IEnumerable<int> data) => string.Join(",", data.GroupBy(n => n).OrderBy(g => g.Key).Select(g => $"{g.Key}×{g.Count()}"));
            int combinations = people.Select(p => string.Join(",", p.Traits.Skip(1).Select(t => t.ID).Order())).Distinct().Count();
            Console.WriteLine($"{pool.Seed} {pool.EraName} {people.Length}人 | 数量 {Histogram(people.Select(p => p.Traits.Count - 1))} " +
                $"| 颜色 {Histogram(traits.Select(t => (int)t.Numbers["Rarity"]))} | 含负值 {negative} 双面 {mixed} " +
                $"带卡 {people.Count(p => p.Traits.Any(t => t.Cards.Count != 0))} 独立组合 {combinations} 水{water}/剑{sword}/{traits.Length} " +
                $"| {SummarizePenalties(people)}");
            foreach (var p in people.Where(HasRed).Concat(people.OrderByDescending(p => p.Traits.Count).Take(1)).Distinct())
                Console.WriteLine($"  {p.Id} {p.Name} {string.Join(" · ", p.Traits.Select(t => t.DisplayName))}");
        }

        private static void Audit(TalentMgr pool)
        {
            foreach (var person in pool.Candidates)
            {
                Check(Primary.All(k => person.BaseStats[k] == 10), "初始八维");
                Check(person.Traits.Count(t => t.Category == "personality") == 1, "性格数量");
                Check(person.Traits.Count(t => t.Category == "spirit_root") <= 1 &&
                    person.Traits.Count(t => t.Category == "physique") <= 1, $"灵根或体质重复 {person.Name}");
                Check(person.Traits.Distinct().Count() == person.Traits.Count, "重复特质");
                Check(person.BonusTraits.All(t => person.Traits.Skip(1).Contains(t)), "加赠没有装入候选人");
                foreach (var t in person.Traits)
                    Check(!person.Traits.Any(other => TraitMgr.Conflicts(t, other)), $"互斥特质 {t.ID}");
                var cards = person.Traits.SelectMany(t => t.Cards).ToArray();
                Check(cards.Distinct().Count() == cards.Length, "重复附卡");
            }
            foreach (var item in pool.Stock)
            {
                Check(item.Total > 0 && item.Total == item.Trait.WorldCount, "入池数量与特质定义不符");
                Check(item.Pending == pool.Candidates.Count(p => p.Traits.Contains(item.Trait) &&
                    !p.BonusTraits.Contains(item.Trait)), "仙苗占用");
                Check(item.Recruited == NpcMgr.Instance.GetAll().Count(npc => npc.HasTrait(item.Trait.ID) &&
                    !pool.IsBonus(npc, item.Trait)), "实际占用");
                Check(item.Available >= 0 && item.Total == item.Pending + item.Available + item.Recruited, "库存守恒");
            }
            foreach (var item in pool.BonusStock)
            {
                Check(item.Pending == pool.Candidates.Count(p => p.BonusTraits.Contains(item.Trait)) &&
                    item.Pending <= item.Allocated && item.Allocated <= item.Requested, "加赠待选份额不符");
                Check(item.Recruited == NpcMgr.Instance.GetAll().Count(npc => npc.HasTrait(item.Trait.ID) &&
                    pool.IsBonus(npc, item.Trait)), "加赠实际占用不符");
            }
        }

        private static Npc FailedBirth(TalentMgr pool, TalentCandidate person)
        {
            var before = pool.Stock.ToArray();
            var bonuses = pool.BonusStock.ToArray();
            var roster = pool.Candidates.ToArray();
            var actors = NpcMgr.Instance.GetAll().ToArray();
            var gift = person.BonusTraits.Concat(person.Traits).First(t => t.Cards.Count > 0);
            var original = gift.Cards;
            try
            {
                gift.Cards = ["missing_for_rollback_check"];
                Reject(() => pool.Recruit(person), "无效卡牌仍出生成功");
            }
            finally { gift.Cards = original; }
            Check(actors.SequenceEqual(NpcMgr.Instance.GetAll()) && before.SequenceEqual(pool.Stock) &&
                bonuses.SequenceEqual(pool.BonusStock) && roster.SequenceEqual(pool.Candidates),
                "失败后未恢复名册或世界");
            return Recruit(pool, person);
        }

        private static Npc Recruit(TalentMgr pool, TalentCandidate person)
        {
            var npc = pool.Recruit(person) ?? throw new InvalidOperationException("合法仙苗未能入世");
            Check(PlaneMgr.Instance.MainPlane.ContainsNpc(npc.Id) && !pool.Candidates.Contains(person), "入世登记");
            Check(npc.GetName() == person.Name && npc.GetGender() == person.Gender && pool.OriginOf(npc) == person, "身份改变");
            var look = npc.AppearanceData;
            var expected = person.Appearance;
            Check(look.Rig == expected.Rig && look.Height == expected.Height && look.Parts.Count == expected.Parts.Count &&
                look.Parts.All(part => expected.Parts[part.Key] == part.Value), "外观改变");
            Check(person.Traits.All(t => npc.HasTrait(t.ID)) &&
                NpcMgr.Instance.TraitSystem.GetTraits(npc.Id).Count == person.Traits.Count, "词条改变");
            Check(person.Traits.All(t => pool.IsBonus(npc, t) == person.BonusTraits.Contains(t)), "入世后词条来源改变");
            foreach (var pair in person.Stats)
                Check(npc.Stats.Get(pair.Key) == pair.Value, $"属性改变 {pair.Key}");
            var cards = npc.GetAllCards().ToArray();
            var initial = GlobalSettingMgr.Instance!.GetList("InitialCardIds").EnumerateArray().Select(item => item.GetString()!);
            Check(cards.Select(c => c.DefineId).Order().SequenceEqual(initial.Concat(person.Traits.SelectMany(t => t.Cards)).Order()),
                "招募后应持有全部初始牌及候选人的特质附卡");
            foreach (var card in cards) Check(NpcSystemCard.ValidateCard(card).Success, $"附卡 {card.DefineId} 校验通过");
            return npc;
        }

        private static void RejectData(Action action, string message)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException(message);
        }

        private static void Reject(Action action, string message)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException(message);
        }

        private static void Check(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
        }
    }
}
