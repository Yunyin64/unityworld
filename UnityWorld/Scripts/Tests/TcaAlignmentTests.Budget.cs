using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Tests;

public static partial class TcaAlignmentTests
{
    private static void VerifyBudget(string dataRoot, TcaEffectMgr manager)
    {
        static void Reject(Action action, string reason)
        {
            try { action(); }
            catch (InvalidDataException error) when (error.Message.Contains(reason)) { return; }
            throw new Exception("没有报告预期的制卡问题：" + reason);
        }

        var patterns = Enumerable.Range(1, 6).Select(n => TcaCostCatalog.GeneratePatterns(n).ToArray()).ToArray();
        Check(patterns.Select(rows => rows.Length).SequenceEqual(new[] { 2, 4, 7, 12, 19, 29 }), "费用分拆数量");
        Check(patterns.SelectMany(rows => rows).Select(row => row.ID).SequenceEqual(
            Enumerable.Range(1, 6).SelectMany(TcaCostCatalog.GeneratePatterns).Select(r => r.ID)), "分拆 ID 稳定");
        Check(GameDataMgr.Instance.TcaCosts.Contains("cost_3_2_1_g0"), "游戏数据目录加载费用定义");
        TcaCostCatalog ReadCosts()
        {
            var definitions = new TcaCostDefineMgr(dataRoot);
            definitions.LoadSnapshot(patterns.Select((rows, i) => ($"Cost{i + 1}.json", JsonSerializer.SerializeToElement(rows))));
            return new TcaCostCatalog(definitions);
        }
        foreach (var row in patterns.SelectMany(rows => rows)) row.Enabled = true;
        var all = ReadCosts();
        var vectors = all.Patterns.SelectMany(row => all.EnumerateCosts(row.ID)).ToArray();
        Check(vectors.Length == 923 && vectors.Distinct().Count() == 923 &&
            vectors.All(v => TcaCost.FromManaCost(v.ToManaCost()) == v), "费用无重且可往返");
        Check(all.EnumerateCosts("cost_3_2_1_g0").Count == 20 && all.EnumerateCosts("cost_3_1_1_g1").Count == 10 &&
            all.Patterns.Where(r => r.Total == 3).Sum(r => all.EnumerateCosts(r.ID).Count) == 56, "三费配色不重计");
        var mixed = new TcaCost(1, 0, 0, 1, 0, 1);
        Check(mixed.ToManaCost().Count == 3 && mixed.ToManaCost()["None"] == 1, "通用只写 None");
        var extra = new Dictionary<string, int> { ["Extra"] = 1 };
        Reject(() => TcaCost.FromManaCost(extra), "Extra");
        Check(extra["Extra"] == 1, "扩展色输入保留");
        Reject(() => new TcaCost(-1, 0, 0, 0, 0, 0).ToManaCost(), "负数");
        foreach (var row in patterns[5]) row.Enabled = row.Specified.Count <= 2;
        int SixCount(TcaCostCatalog c) => c.Patterns.Where(r => r.Total == 6).Sum(r => c.EnumerateCosts(r.ID).Count);
        Check(SixCount(ReadCosts()) == 181, "六费至多两色");
        patterns[5].Single(r => r.Specified.SequenceEqual(new[] { 2, 2, 2 })).Enabled = true;
        Check(SixCount(ReadCosts()) == 191, "单独开启三色行");
        var price = patterns[2].Single(r => r.ID == "cost_3_1_1_g1");
        price.Score = null;
        var unpriced = ReadCosts();
        Reject(() => unpriced.GetScore(mixed), price.ID);
        price.Score = 0;
        Check(ReadCosts().GetScore(mixed) == 0 && unpriced.EnumerateCosts(price.ID).SequenceEqual(all.EnumerateCosts(price.ID)),
            "缺分与零分不影响枚举");
        foreach (var row in patterns[3]) row.Score = row.Specified.FirstOrDefault();
        var four = ReadCosts();
        Check(four.GetScore(new(3, 1, 0, 0, 0, 0)) != four.GetScore(new(2, 2, 0, 0, 0, 0)), "同费分布可分别定价");
        string good = """{"ID":"one","Specified":[1],"Generic":0}""";
        foreach (string invalid in new[] { good + "," + good, good + "," + good.Replace("one", "two"),
            good.Replace("[1]", "[0]"), good.Replace(":0", ":-1"), good.Replace("[1]", "[1,1,1,1,1,1]"),
            good.Replace("[1]", "[2]"), good.Replace(":0", ":0,\"Weight\":-1"), good.Replace(":0", ":0,\"Weight\":1e99") })
            Reject(() => new TcaCostDefineMgr(dataRoot).LoadSnapshot([("Cost1.json", JsonDocument.Parse("[" + invalid + "]").RootElement)]), "Cost1.json[");

        var root = Directory.CreateTempSubdirectory("tca-budget-");
        try
        {
            string directory = root.CreateSubdirectory("Data").FullName;
            string shapes = Path.Combine(root.CreateSubdirectory("Data/Shape").FullName, "Basic.json");
            string fees = root.CreateSubdirectory("Data/TcaCost").FullName;
            File.Copy(Path.Combine(dataRoot, "Data", "GlobalSetting.json"), Path.Combine(directory, "GlobalSetting.json"));
            string original = File.ReadAllText(Path.Combine(dataRoot, "Data", "Shape", "Basic.json"));
            File.WriteAllText(shapes, original);
            var local = new TcaEffectMgr(root.FullName);
            string extraShape = Path.Combine(directory, "Shape", "gongfa.json");
            File.WriteAllText(extraShape, """
                [{"ID":"3","Type":"Backpack","Cells":[{"X":0,"Y":0}]}]
                """);
            bool duplicate = false;
            try { local.GetShapes(); }
            catch (ArgumentException ex) { duplicate = ex.Message.Contains("3"); }
            Check(duplicate, "独立目录在按类型筛选前拒绝跨文件重名");
            File.WriteAllText(extraShape, """
                [{"ID":"bag-three","Type":"Backpack","Cells":[{"X":-1,"Y":0},{"X":0,"Y":0},{"X":1,"Y":0}],"Score":100,"Weight":100}]
                """);
            Reject(() => local.CalculateBudget(new CardDefine { SizeShape = "bag-three", Keywords = ["Passive"] }), "形状");
            Reject(() => local.DrawCost(new Rng(1), fixedShape: "bag-three", passive: true), "形状");
            var family = local.GetShapes(3);
            Check(family.Select(s => s.ID).SequenceEqual(new[] { "3", "L3" }) &&
                family.All(s => s.Score == 9) && local.GetShapes(99).Count == 0, "三格同分，扩展格不计入");
            var card = new CardDefine { SizeShape = "L3", Keywords = ["Passive"] };
            Check(local.CalculateBudget(card).Total == 9, "被动不付费");
            card.Keywords = ["Active"];
            Reject(() => local.CalculateBudget(card), "至少");
            var two = patterns[1].Single(r => r.Specified.Count == 2);
            two.Score = 2;
            two.Weight = 3;
            var three = patterns[2].Where(r => r.ID is "cost_3_g3" or "cost_3_2_1_g0").ToArray();
            foreach (var row in three) row.Weight = 3.5f;
            void SaveCosts()
            {
                File.WriteAllText(Path.Combine(fees, "Cost2.json"), JsonSerializer.Serialize(new[] { two }));
                File.WriteAllText(Path.Combine(fees, "Cost3.json"), JsonSerializer.Serialize(three));
            }
            SaveCosts();
            card.ManaCost = new() { ["Jin"] = 1, ["Huo"] = 1 };
            Check(local.CalculateBudget(card, [2]).Total == 11, "三格二费只加一次形状分");
            Reject(() => local.CalculateBudget(card, equal: true), "配表");
            Reject(() => local.CalculateBudget(card, [1]), "配表");
            var old = local.Costs;
            two.Score = 1;
            SaveCosts();
            Check(old.GetScore(TcaCost.FromManaCost(card.ManaCost)) == 2 && local.CalculateBudget(card).Total == 10, "新旧快照不混用");
            var source = JsonSerializer.Deserialize<ShapeDefine[]>(original);
            var bar = source.Single(s => s.ID == "3");
            void SaveShapes() => File.WriteAllText(shapes, JsonSerializer.Serialize(source));
            bar.Score = 10;
            SaveShapes();
            Check(local.CalculateBudget(card).Space == 9, "改横条不影响 L 形");
            card.SizeShape = "3";
            Check(local.CalculateBudget(card).Space == 10, "重读形状分");
            bar.Score = null;
            SaveShapes();
            Reject(() => local.CalculateBudget(card), "形状 3");
            bar.Score = 9;
            bar.Weight = -1;
            SaveShapes();
            Reject(() => local.GetShapes(), "形状 3");
            File.WriteAllText(shapes, File.ReadAllText(shapes).Replace("\"Weight\":-1", "\"Weight\":1e99"));
            Reject(() => local.GetShapes(), "形状 3");
            bar.Weight = 6;
            SaveShapes();

            for (int seed = 0; seed < 64; seed++)
            {
                var expected = new Rng(seed);
                float shapeRoll = expected.Range(0f, 1f) * 7;
                var draw = local.DrawCost(new Rng(seed), 3, [2, 3]);
                Check(draw.ShapeId == (shapeRoll < 6 ? "3" : "L3"), "三格按 6:1 权重抽，朝向不单独参与抽取");
                Check((draw.Cost.ToManaCost().Values.Sum() == 2) == (expected.Range(0f, 1f) < 0.3f), "跨费档 3:7");
                var locked = local.DrawCost(new Rng(seed), fixedShape: "3", equal: true);
                var replay = new Rng(seed);
                Check(locked.Cost == (replay.Range(0f, 1f) < .5f ? old.EnumerateCosts("cost_3_2_1_g0")[replay.Range(0, 20)]
                    : new TcaCost(0, 0, 0, 0, 0, 3)), "等权结构内均分 20 种配色，每种 1/40");
                Check(local.DrawCost(new Rng(seed), 3, [2, 3]) == draw, "成本可重放");
            }
            foreach (var s in source) s.Weight = s.ID is "2" or "3" ? 1 : 0;
            SaveShapes();
            for (int seed = 0; seed < 12; seed++)
                Check(local.DrawCost(new Rng(seed), equal: true).ShapeId == (new Rng(seed).Range(0f, 1f) < .5f ? "2" : "3"),
                    "形状概率不乘可选费用数量");
            two.Weight = 0;
            SaveCosts();
            Reject(() => local.DrawCost(new Rng(3), totals: [2]), "费用");
            Check(local.DrawCost(new Rng(2), equal: true, fixedCost: TcaCost.FromManaCost(card.ManaCost)).ShapeId == "2",
                "锁定零权重费用可单独抽形状");
            Check(local.DrawCost(new Rng(2), passive: true, fixedShape: "L3").Cost == default, "被动手选零权重形状");
            Reject(() => local.DrawCost(new Rng(0), 1), "形状");

            void Configure(string first, string second)
            {
                var settings = new object[]
                {
                    new { Key = "TcaModeWeights", ListValue = new[] { new { First = first, Second = second, Weight = 1 } } },
                    new { Key = "TcaSlotOrderWeights", ListValue = new[] { new { Kind = "Action", Weight = 1 },
                        new { Kind = "Condition", Weight = 1 }, new { Kind = "Contest", Weight = 1 } } }
                };
                File.WriteAllText(Path.Combine(directory, "GlobalSetting.json"), JsonSerializer.Serialize(settings));
            }
            string actions = Path.Combine(root.CreateSubdirectory("Data/Action").FullName, "values.json");
            File.WriteAllText(Path.Combine(root.CreateSubdirectory("Data/Condition").FullName, "gate.json"),
                """[{"ID":"gate","Tca":{"APIType":"Condition","Score":-1}}]""");
            File.WriteAllText(actions, """[{"ID":"six","Tca":{"APIType":"Action","Score":6}}]""");
            Configure("ConditionAction", null);
            Reject(() => local.Draw(1, new Rng(4), 5, GameDataMgr.Instance.Keywords.Get("Response")), "主关键词");
            Check(local.Draw(8, new Rng(4), 5).All(r => r.Score == 5), "先填六分动作也能接负一分条件");
            Reject(() => local.Draw(1, new Rng(4), 4), "预算");
            Configure("Action", "Contest");
            File.WriteAllText(actions, """
                [{"ID":"zero","Tca":{"APIType":"Action","Weight":0}},
                 {"ID":"costly","Tca":{"APIType":"Action","Score":8}},
                 {"ID":"adjust","Tca":{"APIType":"Action"},"ParamDefs":[{"Name":"X","Type":"Int","Value":[4,6],"Score":[4,6]}]},
                 {"ID":"three","Tca":{"APIType":"Contest","Score":3}}]
                """);
            var pairs = local.Draw(8, new Rng(12), 7);
            Check(pairs.All(r => r.Complete && r.Score == 7 && r.Template.Effects[0].Slots[0].TemplateId == "adjust"),
                "双段预算为第二段预留三分，零权重与超支素材不被抽到");
            var retained = local.DrawSlot(pairs[0].Template, 0, 0, new Rng(8), budget: 7);
            Check(retained.Template == pairs[0].Template && retained.SlotResults[0][0].Message.Contains("预算"), "局部换槽失败保留原卡");
        }
        finally { root.Delete(true); }
        var slash = Material(APIType.Contest, "action_atk", ("Element", "Jin"), ("PhysicalType", "Zhan"));
        TcaCost[] variants = [new(3, 0, 0, 0, 0, 0), new(2, 0, 0, 1, 0, 0), new(2, 0, 1, 0, 0, 0)];
        var mixedFees = manager.DrawVariants(slash, ["3"], [new TcaCost(-1, 0, 0, 0, 0, 0), variants[0]]);
        Check(mixedFees.Count == 2 && mixedFees[0].Result == null && mixedFees[0].Error.Contains("负数") &&
            mixedFees[1].Result?.Score == 11, "非法费用单独报告，后续合法组合仍按相同档位生成");
        var batch = manager.DrawVariants(slash, ["3", "L3"], variants);
        // 攻击点数与评分分开核对。9 攻花 11 分，下一档 10 攻要 13 分。
        Check(batch.Count == 6 && batch.All(v => v.Budget == 11 && v.Result?.Score == 11 &&
            v.Result.Template.Effects[0].Slots[0].Parameters["AttackValue"].GetInt32() == 9 &&
            v.Result.Template.Effects[0].Slots[0].Parameters["Element"].GetString() == "Jin"), "六份独立金系斩击，11 分恰好选到 9 攻");
        batch[0].Result.Template.Effects[0].Slots[0].Parameters.Clear();
        Check(batch[1].Result.Template.Effects[0].Slots[0].Parameters.Count == 3, "变体草稿互不共享参数");
        slash.Parameters["AttackValue"] = JsonSerializer.SerializeToElement(7);
        var partial = manager.DrawVariants(slash, ["2", "3", "L3"], [variants[0]]);
        Check(partial.Count == 3 && partial[0].Budget == 7 && partial[0].Result == null && partial[0].Error.Contains("还缺") &&
            partial.Skip(1).All(r => r.Result?.Score == 7.5 &&
                r.Result.Template.Effects[0].Slots[0].Parameters["AttackValue"].GetInt32() == 7),
            "锁定 7 攻需要 7.5 分，二格差半分时仍保留两份三格结果");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var active = GameDataMgr.Instance.Keywords.Get("Active");
        var random = manager.Draw(32, new Rng(61), 5, active);
        Check(random.All(r => r.Score <= 5 && r.Complete), "预算随机抽取");
        Check(random.Select(r => JsonSerializer.Serialize(r.Template)).SequenceEqual(
            manager.Draw(32, new Rng(61), 5, active).Select(r => JsonSerializer.Serialize(r.Template))), "随机组装可重放");
        Check(manager.Draw(8, new Rng(12), 3, GameDataMgr.Instance.Keywords.Get("Passive")).All(r => r.Score <= 3 &&
            r.Template.Effects.All(e => e.Slots[0].Kind == APIType.Trigger || e.Slots[^1].Kind == APIType.Aura)), "纯被动按主词限制");
        var response = GameDataMgr.Instance.Keywords.Get("Response");
        Check(manager.Draw(8, new Rng(17), 8, response).All(r => r.Complete && r.Score <= 8 &&
            r.Template.Effects.Count(e => e.Slots[0].Kind == APIType.Trigger) == 1 &&
            r.Template.Effects.Count(e => e.Slots[^1].Kind == APIType.Contest) <= 1), "响应抽取只有一个发动时机，符合预算且最多一段拼点");
        Reject(() => manager.Draw(1, new Rng(17), -1_000_000, response), "预算");
        Console.WriteLine($"TCA_BUDGET_OK draws=80 ms={clock.ElapsedMilliseconds}");
    }
}
