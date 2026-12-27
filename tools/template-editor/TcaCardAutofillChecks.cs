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
            "Completeness": 0.8, "BackpackShape": "Wu5",
            "ScanMode": "Outward"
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
        var exampleFields = example.GetProperty("Cultivation");
        var draftFields = context.GetProperty("Draft").GetProperty("Cultivation");
        check(context.GetProperty("Options").GetProperty("ScanMode").EnumerateArray().Select(item => item.GetString())
                .SequenceEqual(new[] { "TopDown", "LeftToRight", "Outward" }) &&
            draftFields.GetProperty("ScanMode").GetString() == "Outward" &&
            draftFields.GetProperty("BackpackShape").GetString() == method.BackpackShape &&
            !draftFields.TryGetProperty("ScanCenter", out _), "草稿只引用形状");
        var options = context.GetProperty("Options");
        check(options.GetProperty("Shapes").EnumerateArray().All(item => catalog.GetShape(item.GetProperty("Id").GetString()!)!.Type == ShapeType.Card) &&
            options.GetProperty("BackpackShapes").EnumerateArray().All(item => catalog.GetShape(item.GetProperty("Id").GetString()!)!.Type == ShapeType.Backpack) &&
            options.GetProperty("Shapes").EnumerateArray().Single(item => item.GetProperty("Id").GetString() == "3")
                .GetProperty("Width").GetInt32() == 3, "卡形与背包分开，有符号偏移保留完整跨度");
        check(examples.GetArrayLength() <= 4 &&
            example.GetProperty("Keywords").EnumerateArray().Select(value => value.GetString()).SequenceEqual(exampleCard.Keywords) &&
            JsonSerializer.Deserialize<Dictionary<string, int>>(example.GetProperty("ManaCost"))!.SequenceEqual(exampleCard.ManaCost) &&
            exampleFields.GetProperty("PathType").GetString() == exampleMethod.PathType.ToString() &&
            exampleFields.GetProperty("RealmLevel").GetInt32() == exampleMethod.RealmLevel &&
            exampleFields.GetProperty("MaxPoint").GetInt32() == exampleMethod.MaxPoint &&
            exampleFields.GetProperty("Completeness").GetSingle() == exampleMethod.Completeness &&
            exampleFields.GetProperty("ScanMode").GetString() == exampleMethod.ScanMode.ToString() &&
            exampleFields.GetProperty("BackpackShape").GetString() == exampleMethod.BackpackShape,
            "实卡样例保留背包引用");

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
                    BackpackShape: "Wu5", ScanMode: BackpackScanMode.Outward } &&
                filled.Cultivation.Points.Single() is { RefId: "tca_sample_check", Threshold: 40 } &&
                filled.Cultivation.BackpackLevels.Single().BackpackShape == "Rect5",
                "纯 JSON 与围栏回复均保留原名和奖励，单格扩圈取唯一本体格");
        }

        var pair = JsonNode.Parse(Reply)!.AsObject();
        pair["SizeShape"] = "2";
        string valid = pair.ToJsonString();
        var right = TcaCardAutofill.Prepare(valid, "天海锻体决", result.Template, draft, method, catalog);
        var store = new TcaSampleStore(Path.Combine(catalog.DataRoot, "scan-samples"));
        store.Save(sample with { Card = right.Card, Cultivation = right.Cultivation });
        var reopened = store.Load(out var errors).Single();
        check(errors.Count == 0 && reopened.Cultivation?.ScanMode == BackpackScanMode.Outward &&
            reopened.Cultivation.GetBackpackDefinition(1, reopened.Card, catalog.GetShape).ScanCenter == new BackpackCell(2, 2) &&
            reopened.Cultivation.Points.Single().RefId == "tca_sample_check", "重新打开两格样本仍以共同原点为中心，奖励未变");
        foreach (string field in new[] { "ScanCenter", "BackpackWidth", "BackpackHeight", "MainCardCells", "Cells" })
        {
            pair["Cultivation"]![field] = 1;
            Reject(pair.ToJsonString(), field);
            pair["Cultivation"]!.AsObject().Remove(field);
        }
        Reject(Reply.Replace("Wu5", "1"), "BackpackShape");
        Reject(Reply.Replace("Wu5", "not-found"), "BackpackShape");
        Reject(Reply.Replace("Outward", "Down"), "ScanMode");
        Reject(Reply.Replace("\"ScanMode\": \"Outward\"", "\"ScanMode\": null"), "ScanMode");
        Reject(valid, "草稿已变化", draftChanged: true);
        string shapeFile = Path.Combine(catalog.DataRoot, "Data", "Shape", "signed.json");
        File.WriteAllText(shapeFile, """
            [{"ID":"hollow-pair","Type":"Card","Cells":[{"X":-1,"Y":0},{"X":1,"Y":0}]}]
            """);
        try
        {
            Reject(valid, "玩法数据已变化");
            var current = TemplateCatalog.Load(catalog.DataRoot);
            var hollow = JsonNode.Parse(valid)!.AsObject();
            hollow["SizeShape"] = "hollow-pair";
            var answer = TcaCardAutofill.Prepare(hollow.ToJsonString(), "天海锻体决", result.Template, draft, method, current);
            check(answer.Cultivation!.GetBackpackDefinition(1, answer.Card, current.GetShape)
                .MainCardCells.SequenceEqual([new(1, 2), new(3, 2)]), "空心卡回填保留负偏移，中心不补格");
        }
        finally { File.Delete(shapeFile); }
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
        var eventDraft = TemplateJson.Clone(ordinary.Card);
        eventDraft.Keywords = ["Response", "FaShu"];
        var eventText = TcaEffectText.Describe(result, TcaCardProperties.UsesEventTrigger(eventDraft, catalog));
        check(eventText.Description.Contains("才发动") && eventText.Description != TcaEffectText.Describe(result).Description,
            "同一带条件的事件段用于整卡发动时明确写出支付门槛");
        ordinaryReply["Keywords"] = new JsonArray(JsonValue.Create("Response"), JsonValue.Create("FaShu"));
        Reject(ordinaryReply.ToJsonString(), "事件的用途");
        var filledEvent = TcaCardAutofill.Prepare(ordinaryReply.ToJsonString(), "潮生掌", result.Template,
            eventDraft, null, catalog).Card;
        filledEvent.Desc = eventText.Description;
        var eventStore = new TcaSampleStore(Path.Combine(catalog.DataRoot, "event-samples"));
        var savedEvent = new TcaCardSample(Guid.NewGuid(), DateTimeOffset.UtcNow, filledEvent, result.Template, result.Score!.Value, null);
        eventStore.Save(savedEvent);
        var reopenedEvent = eventStore.Load(out var eventErrors).Single(row => row.Id == savedEvent.Id);
        check(eventErrors.Count == 0 && reopenedEvent.Card.Keywords.SequenceEqual(eventDraft.Keywords) &&
            reopenedEvent.Card.Desc == eventText.Description &&
            reopenedEvent.Effects.Effects[0].Slots[0].Parameters["Subject"].GetString() == "Self" &&
            reopenedEvent.Effects.Effects[0].Slots[1].Parameters["ManaElement"].GetString() == "Huo",
            "响应主词、法术身份、事件主语和卡牌发动条件可以保存并回选");
        var corrected = TcaCardAutofill.Prepare(Reply.Replace("天海锻体决", "天海锻体诀"), "天海锻体决",
            result.Template, draft, method, catalog);
        check(corrected.Card.DisplayName == "天海锻体决", "模型改了功法名中的同音字时仍保留用户原字");

        Reject(Reply.Replace("\"Rarity\": 0", "\"Rarity\": 4"), "Rarity");
        Reject(Reply.Replace("\"SizeShape\": \"1\"", "\"SizeShape\": \"不存在\""), "形状");
        Reject(Reply.Replace("{ \"None\": 1 }", "{}"), "灵元");
        Reject(Reply.Replace("\"MaxPoint\": 120", "\"MaxPoint\": 39"), "卡牌奖励");
        Reject(Reply.Replace("\"Completeness\": 0.8", "\"Completeness\": 1.2"), "Completeness");
        Reject(Reply.Replace("\"SizeShape\": \"1\"", "\"SizeShape\": \"Wu5\""), "形状");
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
