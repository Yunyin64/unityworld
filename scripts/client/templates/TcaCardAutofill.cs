using System;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Templates;

/// <summary>把当前的 TCA 组合和编辑器可填写的属性投影给模型。</summary>
internal static partial class TcaCardAutofill
{
    private static readonly JsonSerializerOptions PromptJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    internal const string Instructions = """
        你在为修仙游戏的 TCA 工作台填写当前卡牌。Intent 是策划的原话，Effect 是已选好的牌效。
        结合两者判断卡名、卡型和费用等基础属性。指定的卡名逐字照录，不改字。
        用户只给出「天海锻体决」时，卡名就填「天海锻体决」，按功法推断配套资料。
        「给这张普通卡起名叫潮生掌」的卡名是「潮生掌」，Cultivation 填 null。
        数值参考当前牌效、Draft 和 Examples 中的实卡。没有要求改动的已填属性优先沿用。
        SizeShape 和 Keywords 使用 Options 中的 ID。Keywords 必须恰有一个 IsMain 关键词。
        有 Contest 槽的卡必须选 Active。含无额外触发的 Action 段时，不能选 Passive。
        只选与牌效及卡型有关的关键词。程序会按牌效补 Contest 和 SubPassive。
        费用的每一项都是正整数。None 表示任意灵元，非 Passive 卡至少需要一份费用。
        Rarity 使用 0 普通、1 非常规、2 稀有、3 传说。
        功法加 GongFa，并按所选卡形填写 Cultivation 的全部六项。道途用 Ling（灵修）、Wu（武修）、Hun（魂修）。
        境界为非负整数（0 表示通用），修炼上限为正整数，完整度为 0 至 1。
        一级背包宽高是 1 至 100 的整数，必须装得下所选卡形，并参考已有奖励所需的最低上限。
        只输出以下结构的一个 JSON 对象。普通卡也填写 Cultivation 字段，值为 null。
        {"DisplayName":"天海锻体决","SizeShape":"1","Rarity":0,"ManaCost":{"None":1},"Keywords":["Active","GongFa"],"Cultivation":{"PathType":"Wu","RealmLevel":2,"MaxPoint":120,"Completeness":0.8,"BackpackWidth":6,"BackpackHeight":4}}
        """;

    internal static string BuildUserMessage(string intent, TcaEffectResult effects, CardDefine card,
        CultivationDefine? cultivation, TemplateCatalog catalog)
    {
        var stages = effects.Template.Effects;
        var cultivationDraft = card.Keywords.Contains("GongFa") ? cultivation : null;
        CardKeywordRoles.TryGetMain(card.Keywords, catalog.GetKeyword, out string main, out _);
        bool hasContest = TcaCardProperties.HasContest(effects.Template);
        bool hasUntriggeredAction = TcaCardProperties.HasUntriggeredAction(effects.Template);

        // 把用得上的已存卡压缩成几个数值参照。功法卡从同 ID 的定义补配套数据。
        var examples = catalog.Cards
            .Where(example => !string.IsNullOrWhiteSpace(example.DisplayName))
            .OrderByDescending(example => (!hasContest || example.Keywords.Contains("Active")) &&
                (!hasUntriggeredAction || !example.Keywords.Contains("Passive")))
            .ThenByDescending(example => example.Keywords.Contains(main))
            .GroupBy(example => example.Keywords.Contains("GongFa"))
            .SelectMany(group => group.Select(example => new
                {
                    Card = example,
                    Cultivation = group.Key ? catalog.GetCultivation(example.ID) : null
                })
                .Where(example => !group.Key || example.Cultivation != null)
                .Take(2)
                .Select(example => new
                {
                    example.Card.DisplayName, example.Card.Keywords, example.Card.ManaCost,
                    Cultivation = DescribeCultivation(example.Cultivation, readSavedLayout: true)
                }));

        return JsonSerializer.Serialize(new
        {
            Intent = intent,
            Effect = new
            {
                Text = TcaEffectText.Describe(effects).Description,
                Modes = stages.Select(stage => stage.Mode.ToString()),
                Slots = stages.Select(stage => stage.Slots.Select(slot => slot.Kind.ToString())),
                effects.Score
            },
            Draft = new
            {
                card.DisplayName, card.SizeShape, card.Rarity, card.ManaCost, card.Keywords,
                Cultivation = DescribeCultivation(cultivationDraft),
                MinimumMaxPointForRewards = cultivationDraft?.Points?.Where(point => point.Type == CultivationPointType.Card)
                    .Select(point => point.Threshold).DefaultIfEmpty().Max()
            },
            Options = new
            {
                Shapes = catalog.Shapes.Where(shape => shape.Cells is { Count: > 0 }).Select(shape => new
                {
                    Id = shape.ID, Name = string.IsNullOrWhiteSpace(shape.DisplayName) ? shape.ID : shape.DisplayName,
                    Width = shape.Cells.Max(cell => cell.X) + 1, Height = shape.Cells.Max(cell => cell.Y) + 1
                }),
                Keywords = catalog.KeywordIds.Select(catalog.GetKeyword).OfType<KeywordDefine>()
                    .Select(keyword => new { Id = keyword.ID, keyword.IsMain }),
                ManaCostKeys = Enum.GetNames<BaseElementType>().Where(key => ElementType.IsKnownCostKey(key, _ => false))
                    .Concat(catalog.ExtraElements.Select(element => element.ID)).Distinct(StringComparer.Ordinal),
                Rarity = new[] { 0, 1, 2, 3 },
                PathType = new[] { nameof(PracticePath.Ling), nameof(PracticePath.Wu), nameof(PracticePath.Hun) }
            },
            Examples = examples
        }, PromptJson);
    }

    private static object? DescribeCultivation(CultivationDefine? data, bool readSavedLayout = false)
    {
        if (data == null) return null;
        var layout = readSavedLayout ? data.BackpackLevels?.FirstOrDefault(level => level.Level == 1) : null;
        return new
        {
            PathType = data.PathType.ToString(), data.RealmLevel, data.MaxPoint, data.Completeness,
            BackpackWidth = layout?.Width ?? data.BackpackWidth,
            BackpackHeight = layout?.Height ?? data.BackpackHeight
        };
    }
}
