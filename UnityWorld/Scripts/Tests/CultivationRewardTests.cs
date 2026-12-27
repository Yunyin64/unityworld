using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

/// <summary>用正式数据加载及出生入口验收功法奖励。</summary>
internal static partial class CultivationRewardTests
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };
    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException("功法奖励断言失败：" + detail);
    }

    // 抽选与失败重试使用独立的三个节点，不从正式功法拷贝进度或奖励。
    internal static CultivationDefine MetalFixture(string id) => new()
    {
        ID = id, DisplayName = "金系抽选样本", PathType = PracticePath.Ling,
        ScanMode = BackpackScanMode.TopDown, BackpackShape = "Rect5", MaxPoint = 100,
        Points = [
            new() { Threshold = 25, RefId = "card_jin_slash" },
            new() { Threshold = 50, Type = CultivationPointType.CardDraw, RequiredTags = ["验收金", "验收攻击"] },
            new() { Threshold = 80, RefId = "card_jin_armor_break" }
        ]
    };

    internal static void Run()
    {
        WorldMgr.End();
        var temp = Directory.CreateTempSubdirectory("unityworld-cultivation-rewards-");
        try
        {
            string source = Path.Combine(AppContext.BaseDirectory, "Data");
            string data = Path.Combine(temp.FullName, "Data");
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(data, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
            WriteWeekFixture(data);
            string methodsFile = Path.Combine(data, "Practice", "GongFa", "reward-fixtures.json");
            var method = MetalFixture("test_reward_metal");
            var second = MetalFixture("test_reward_second");
            void SaveMethods() => File.WriteAllText(methodsFile, JsonSerializer.Serialize(new[] { method, second }, Json));
            SaveMethods();
            File.WriteAllText(Path.Combine(data, "Card", "reward-fixtures.json"), JsonSerializer.Serialize(
                new[] { method, second }.Select(d => new { d.ID, d.DisplayName, SizeShape = "1", Keywords = new[] { "GongFa", "Passive" } })));
            void Reject(string field)
            {
                try { WorldMgr.Initialize(12345, temp.FullName); }
                catch (Exception ex) when (ex.ToString().Contains(field, StringComparison.Ordinal)) { return; }
                throw new InvalidOperationException("启动应拒绝 " + field);
            }

            method.Points[1].Threshold = 101;
            SaveMethods();
            Reject("Threshold");
            method.Points[1].Threshold = 50;
            method.Points[1].RequiredTags.Clear();
            SaveMethods();
            Reject("RequiredTags");
            method.Points[1].RequiredTags = ["空交集"];
            SaveMethods();
            Reject("空交集");

            method.Points[1].RequiredTags = ["验收金", "验收攻击"];
            var fixedPoint = second.Points[0];
            second.Points[0] = new() { Threshold = 25, Type = CultivationPointType.Modifier };
            SaveMethods();
            Reject("StatModifiers");
            second.Points[0].StatModifiers = [new() { StatId = "QiXue", Value = 2 }, new() { StatId = "missing_stat", Value = 1 }];
            SaveMethods();
            Reject("missing_stat");
            second.Points[0].StatModifiers = [new() { StatId = "QiXue", Value = 2 }];
            second.Points[0].RefId = "unexpected_reference";
            SaveMethods();
            Reject("unexpected_reference");
            second.Points[0] = fixedPoint;
            second.Points[1].RequiredTags = ["验收唯一"];
            SaveMethods();
            // 仅改一张卡的 JSON，同一个节点在下次加载时应随之更新。
            string addedCard = Path.Combine(data, "Card", "added-card.json");
            File.WriteAllText(addedCard, """[{"ID":"test_new_card","SizeShape":"1","Tags":["验收金","验收攻击"]}]""");
            WorldMgr.Initialize(12345, temp.FullName);
            Check(CultivationDefineMgr.Instance.Get(method.ID).Points[1].MatchingCardIds.Contains("test_new_card"),
                "新卡带齐标签，自动参加现有节点的抽取");
            WorldMgr.End();
            File.WriteAllText(addedCard, """[{"ID":"test_new_card","SizeShape":"1","Tags":[]}]""");
            WorldMgr.Initialize(12345, temp.FullName);
            var loaded = CultivationDefineMgr.Instance.Get(method.ID);
            var other = CultivationDefineMgr.Instance.Get(second.ID);
            Check(loaded.Points[0].Threshold == 25 && loaded.Points[0].Type == CultivationPointType.Card &&
                loaded.Points[0].RefId == "card_jin_slash" && loaded.Points[2].Threshold == 80 &&
                loaded.Points[2].RefId == "card_jin_armor_break", "反序列化两侧固定节点");
            Check(loaded.Points[1].Type == CultivationPointType.CardDraw && loaded.Points[1].Threshold == 50 &&
                loaded.Points[1].RequiredTags.SequenceEqual(["验收金", "验收攻击"]), "反序列化抽取节点");
            Check(loaded.Points[1].MatchingCardIds.SequenceEqual(["test_draw_a", "test_draw_b", "test_draw_c"]) &&
                other.Points[1].MatchingCardIds.SequenceEqual(["test_draw_a"]), "全量卡定义按各节点标签匹配");
            var cycle = CultivationDefineMgr.Instance.Get("Ling_WuXinLunZhuan");
            Check(cycle.Points.Select(p => p.Type).SequenceEqual([CultivationPointType.Card, CultivationPointType.Modifier,
                CultivationPointType.Card, CultivationPointType.Card, CultivationPointType.CardDraw]) &&
                cycle.Points[2].Threshold == cycle.Points[3].Threshold, "轮转功属性、同点攻防和抽选并存");
            Check(string.IsNullOrEmpty(cycle.Points[1].RefId) &&
                cycle.Points[1].StatModifiers is [{ StatId: "ManaDrawCost", Type: UnityWorld.Core.ModifierType.Flat, Value: 1 }],
                "轮转功直接配置每轮基础抽灵加一");
            Check(CultivationDefineMgr.Instance.Get("Ling_ShaRui").Points.All(p => p.Type == CultivationPointType.Card),
                "全固定功法正常加载");
            foreach (var (id, element) in new[] { ("Ling_XuanRui", "Jin"), ("Ling_XuanSheng", "Mu"),
                ("Ling_XuanHai", "Shui"), ("Ling_XuanYan", "Huo"), ("Ling_XuanDe", "Tu") })
            {
                var book = CultivationDefineMgr.Instance.Get(id);
                var nodes = book.Points.GroupBy(p => p.Threshold).OrderBy(g => g.Key).ToArray();
                string suffix = element.ToLowerInvariant();
                Check(nodes.Length == 6 && nodes[0].Key > 0 && nodes[^1].Key == book.MaxPoint &&
                    nodes.SelectMany(g => g.Where(p => p.Type == CultivationPointType.Card)).Select(p => p.RefId)
                        .SequenceEqual([$"card_basic_buff_{suffix}", $"card_ling_yu_qi_{suffix}",
                            $"card_ling_xuan_shield_{suffix}", "card_ling_hua_ling", $"card_ling_xuan_shot_{suffix}"]) &&
                    nodes.Select(g => g.Count(p => p.Type == CultivationPointType.CardDraw)).SequenceEqual([0, 1, 1, 1, 0, 0]) &&
                    nodes[0].Single(p => p.Type == CultivationPointType.Modifier).StatModifiers.Single().StatId == $"Affinity{element}" &&
                    nodes[^1].Single().StatModifiers.Single().StatId == "QiGan",
                    $"{id}有六个非零节点，五张固定法术、三次抽选及两项属性奖励");
            }
            Console.WriteLine("CULTIVATION_REWARD_CONFIG_OK");
            string picked = BirthMatrix();
            WorldMgr.End();
            WorldMgr.Initialize(12345, temp.FullName);
            Check(BirthMatrix() == picked, "同种子重放 NPC 所选卡序列");
            loaded = CultivationDefineMgr.Instance.Get(method.ID);
            Sampling(loaded);
            ModifierClaims(loaded);
            InstanceClaims(loaded, data);
            ProgressAndRetry(loaded, data);
            var plane = PlaneMgr.Instance.MainPlane;
            Week(plane, plane.Tiles.Keys.First(plane.CanWalk));
        }
        finally
        {
            WorldMgr.End();
            if (temp.Parent?.FullName != Path.TrimEndingDirectorySeparator(Path.GetTempPath()) ||
                !temp.Name.StartsWith("unityworld-cultivation-rewards-", StringComparison.Ordinal))
                throw new InvalidOperationException("功法测试临时目录异常：" + temp.FullName);
            temp.Delete(recursive: true);
        }
    }
}
