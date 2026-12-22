using System.Text.Json;
using System.Text.Json.Nodes;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Templates;

internal static class TcaCardAutofillChecks
{
    private const string Reply = """
        {
          "DisplayName": "天海锻体决",
          "SizeShape": "1",
          "Rarity": 0,
          "ManaCost": { "None": 1 },
          "Keywords": ["Active", "GongFa"],
          "Cultivation": {
            "PathType": "Wu", "RealmLevel": 2, "MaxPoint": 120,
            "Completeness": 0.8, "BackpackWidth": 6, "BackpackHeight": 4,
            "ScanMode": "Outward", "ScanCenter": null
          }
        }
        """;

    internal static void Run(TemplateCatalog catalog, TcaEffectResult result, TcaCardSample sample, Action<bool, string> check)
    {
        var draft = sample.Card;
        var method = sample.Cultivation!;
        string draftBefore = JsonSerializer.Serialize(draft, TemplateJson.Options);
        string methodBefore = JsonSerializer.Serialize(method, TemplateJson.Options);
        using var request = JsonDocument.Parse(TcaCardAutofill.BuildUserMessage("天海锻体决", result, draft, method, catalog));
        var context = request.RootElement;
        check(context.GetProperty("Intent").GetString() == "天海锻体决" &&
            context.GetProperty("Effect").GetProperty("Text").GetString() == draft.Desc &&
            context.GetProperty("Effect").GetProperty("Modes")[0].GetString() == nameof(TcaMode.TriggerConditionAction) &&
            context.GetProperty("Draft").GetProperty("MinimumMaxPointForRewards").GetInt32() == 40,
            "TCA AI 请求包含原话、当前牌效、模式和手填奖励所需的修炼下限");
        var examples = context.GetProperty("Examples");
        var example = examples.EnumerateArray().First(item => item.GetProperty("Cultivation").ValueKind == JsonValueKind.Object);
        var exampleCard = catalog.Cards.First(card => card.DisplayName == example.GetProperty("DisplayName").GetString() &&
            card.Keywords.Contains("GongFa") && catalog.GetCultivation(card.ID) != null);
        var exampleMethod = catalog.GetCultivation(exampleCard.ID)!;
        var exampleLayout = exampleMethod.BackpackLevels.FirstOrDefault(level => level.Level == 1);
        var exampleFields = example.GetProperty("Cultivation");
        var draftFields = context.GetProperty("Draft").GetProperty("Cultivation");
        check(context.GetProperty("Options").GetProperty("ScanMode").EnumerateArray().Select(item => item.GetString())
                .SequenceEqual(new[] { "TopDown", "LeftToRight", "Outward" }) &&
            draftFields.GetProperty("ScanMode").GetString() == "Outward" &&
            draftFields.GetProperty("ScanCenter").Deserialize<BackpackCell>() == new BackpackCell(3, 1) &&
            draftFields.GetProperty("MainCardCells").GetArrayLength() == 2, "草稿带三种扫法选项、实际本体与右格圆心");
        check(examples.GetArrayLength() <= 4 &&
            example.GetProperty("Keywords").EnumerateArray().Select(value => value.GetString()).SequenceEqual(exampleCard.Keywords) &&
            JsonSerializer.Deserialize<Dictionary<string, int>>(example.GetProperty("ManaCost"))!.SequenceEqual(exampleCard.ManaCost) &&
            exampleFields.GetProperty("PathType").GetString() == exampleMethod.PathType.ToString() &&
            exampleFields.GetProperty("RealmLevel").GetInt32() == exampleMethod.RealmLevel &&
            exampleFields.GetProperty("MaxPoint").GetInt32() == exampleMethod.MaxPoint &&
            exampleFields.GetProperty("Completeness").GetSingle() == exampleMethod.Completeness &&
            exampleFields.GetProperty("ScanMode").GetString() == exampleMethod.ScanMode.ToString() &&
            exampleFields.GetProperty("ScanCenter").Deserialize<BackpackCell?>() == exampleMethod.GetBackpackDefinition(1).ScanCenter &&
            exampleFields.GetProperty("BackpackWidth").GetInt32() == (exampleLayout?.Width ?? exampleMethod.BackpackWidth) &&
            exampleFields.GetProperty("BackpackHeight").GetInt32() == (exampleLayout?.Height ?? exampleMethod.BackpackHeight),
            "TCA AI 的功法样例按实卡 ID 读取费用、关键词、扫法和圆心");

        var emptyData = Path.Combine(catalog.DataRoot, "ai-empty-catalog", "Data");
        foreach (string dir in new[] { "Card", "Npc", "Practice/GongFa", "Equip", "Stat" })
            Directory.CreateDirectory(Path.Combine(emptyData, dir));
        File.Copy(Path.Combine(catalog.DataRoot, "Data", "KeywordDefines.json"), Path.Combine(emptyData, "KeywordDefines.json"));
        var emptyCatalog = TemplateCatalog.Load(Path.GetDirectoryName(emptyData)!);
        using var emptyRequest = JsonDocument.Parse(TcaCardAutofill.BuildUserMessage("天海锻体决", result, draft, method, emptyCatalog));
        check(emptyRequest.RootElement.GetProperty("Examples").GetArrayLength() == 0,
            "没有实卡可参考时仍能构造 TCA AI 请求");

        foreach (string content in new[] { Reply, "```json\n" + Reply + "\n```" })
        {
            string body = JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } });
            var filled = TcaCardAutofill.Prepare(TcaAiClient.ReadContent(body), "天海锻体决", result.Template, draft, method, catalog);
            check(filled.Card.DisplayName == "天海锻体决" && filled.Card.ID == draft.ID && filled.Card.Desc == draft.Desc &&
                filled.Card.Keywords.SequenceEqual(new[] { "Active", "GongFa" }) && filled.Card.ManaCost["None"] == 1 &&
                filled.Cultivation is { PathType: PracticePath.Wu, RealmLevel: 2, MaxPoint: 120, Completeness: 0.8f,
                    BackpackWidth: 6, BackpackHeight: 4, ScanMode: BackpackScanMode.Outward } &&
                filled.Cultivation.Points.Single() is { RefId: "tca_sample_check", Threshold: 40 } &&
                filled.Cultivation.BackpackLevels.Single().ScanCenter == new BackpackCell(2, 1),
                "纯 JSON 与围栏回复均保留原名和奖励，单格扩圈取唯一本体格");
        }

        var pair = JsonNode.Parse(Reply)!.AsObject();
        pair["SizeShape"] = "2";
        Reject(pair.ToJsonString(), "ScanCenter");
        pair["Cultivation"]!["ScanCenter"] = new JsonObject { ["X"] = 3, ["Y"] = 1 };
        string valid = pair.ToJsonString();
        var right = TcaCardAutofill.Prepare(valid, "天海锻体决", result.Template, draft, method, catalog);
        var store = new TcaSampleStore(Path.Combine(catalog.DataRoot, "scan-samples"));
        store.Save(sample with { Card = right.Card, Cultivation = right.Cultivation });
        var reopened = store.Load(out var errors).Single();
        check(errors.Count == 0 && reopened.Cultivation?.ScanMode == BackpackScanMode.Outward &&
            reopened.Cultivation.GetBackpackDefinition(1).ScanCenter == new BackpackCell(3, 1) &&
            reopened.Cultivation.Points.Single().RefId == "tca_sample_check", "重新打开两格样本仍为右格圆心，奖励未变");
        Reject(valid.Replace("Outward", "LeftToRight"), "ScanCenter");
        pair["SizeShape"] = "L3";
        Reject(pair.ToJsonString(), "ScanCenter");
        Reject(Reply.Replace("Outward", "Down"), "ScanMode");
        Reject(Reply.Replace("\"ScanMode\": \"Outward\",", ""), "ScanMode");
        Reject(Reply.Replace("\"ScanCenter\": null", "\"ScanCenter\": null, \"ScanCenter\": null"), "ScanCenter");
        Reject(valid, "草稿已变化", draftChanged: true);
        bool cancelled = false;
        try { TcaCardAutofill.Prepare(valid, "", result.Template, draft, method, catalog, cancellationToken: new(true)); }
        catch (OperationCanceledException) { cancelled = true; }
        check(cancelled, "已取消请求不回填");

        var ordinaryReply = JsonNode.Parse(Reply)!.AsObject();
        ordinaryReply["DisplayName"] = "潮生拳";
        ordinaryReply["Keywords"] = new JsonArray(JsonValue.Create("Active"));
        ordinaryReply["Cultivation"] = null;
        var ordinary = TcaCardAutofill.Prepare(ordinaryReply.ToJsonString(), "给这张普通卡起名叫潮生掌",
            result.Template, draft, method, catalog);
        check(ordinary.Card.DisplayName == "潮生掌" && ordinary.Cultivation == null &&
            ordinary.Card.Keywords.SequenceEqual(new[] { "Active" }), "普通卡沿用策划的原名并清空配套表单");
        var corrected = TcaCardAutofill.Prepare(Reply.Replace("天海锻体决", "天海锻体诀"), "天海锻体决",
            result.Template, draft, method, catalog);
        check(corrected.Card.DisplayName == "天海锻体决", "模型改了功法名中的同音字时仍保留用户原字");

        Reject(Reply.Replace("\"Rarity\": 0", "\"Rarity\": 4"), "Rarity");
        Reject(Reply.Replace("\"SizeShape\": \"1\"", "\"SizeShape\": \"不存在\""), "形状");
        Reject(Reply.Replace("{ \"None\": 1 }", "{}"), "灵元");
        Reject(Reply.Replace("\"MaxPoint\": 120", "\"MaxPoint\": 39"), "卡牌奖励");
        Reject(Reply.Replace("\"Completeness\": 0.8", "\"Completeness\": 1.2"), "Completeness");
        Reject(Reply.Replace("\"SizeShape\": \"1\"", "\"SizeShape\": \"3\"")
            .Replace("\"BackpackWidth\": 6", "\"BackpackWidth\": 1"), "背包至少");
        Reject(Reply.Replace("\"PathType\": \"Wu\"", "\"PathType\": \"None\""), "PathType");
        Reject("{", "JSON");
        var missingMethod = JsonNode.Parse(Reply)!.AsObject();
        missingMethod["Cultivation"] = null;
        Reject(missingMethod.ToJsonString(), "配套数据");
        check(JsonSerializer.Serialize(draft, TemplateJson.Options) == draftBefore &&
            JsonSerializer.Serialize(method, TemplateJson.Options) == methodBefore, "回填校验只操作副本，未改动原卡牌及功法");

        void Reject(string reply, string expected, bool draftChanged = false)
        {
            string? reason = null;
            try { TcaCardAutofill.Prepare(reply, "天海锻体决", result.Template, draft, method, catalog, draftChanged); }
            catch (InvalidDataException failure) { reason = failure.Message; }
            check(reason?.Contains(expected, StringComparison.Ordinal) == true, $"非法 TCA AI 回包报告对应问题 {expected}");
        }
    }
}
