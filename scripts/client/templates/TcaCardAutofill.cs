using System;
using System.IO;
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
        有 Contest 槽的卡可以选主动或响应主词，带 Trigger 的拼点段只能选响应主词。含无额外触发的 Action 段时，不能选 Passive。
        保留草稿主词的 UsesEventTrigger 设置。为真时需要正费用和唯一一个带 Trigger 的动作或拼点段。
        此时该段 Trigger 和可选 Condition 决定整卡是否发动。主动卡的附带 Trigger 只管本段，不为末格另填 Trigger。
        只选与牌效及卡型有关的关键词。程序会按牌效补 Contest 和 SubPassive。
        费用的每一项都是正整数。None 表示任意灵元，非 Passive 卡至少需要一份费用。
        Rarity 使用 0 普通、1 非常规、2 稀有、3 传说。
        功法加 GongFa，并按所选卡形填写 Cultivation 的全部六项。道途用 Ling（灵修）、Wu（武修）、Hun（魂修）。
        境界为非负整数（0 表示通用），修炼上限为正整数，完整度为 0 至 1。
        SizeShape 只从 Shapes 选卡形，BackpackShape 只从 BackpackShapes 选一级背包 ID。保持原有奖励所需的最低上限。
        ScanMode 只用 TopDown（逐行从上到下）、LeftToRight（逐列从左到右）、Outward（从功法格扩圈）。
        卡形与背包的 (0,0) 必须对齐，本体全部落在背包有效格内且不压装备格。只填 ID，不写坐标或宽高。
        只输出以下结构的一个 JSON 对象。普通卡也填写 Cultivation 字段，值为 null。
        {"DisplayName":"天海锻体决","SizeShape":"2","Rarity":0,"ManaCost":{"None":1},"Keywords":["Active","GongFa"],"Cultivation":{"PathType":"Wu","RealmLevel":2,"MaxPoint":120,"Completeness":0.8,"BackpackShape":"Wu5","ScanMode":"Outward"}}
        """;

    internal static string BuildUserMessage(string intent, TcaEffectResult effects, CardDefine card,
        CultivationDefine? cultivation, TemplateCatalog catalog)
    {
        var stages = effects.Template.Effects;
        var cultivationDraft = card.Keywords.Contains("GongFa") ? cultivation : null;
        CardSystemKeyword.TryGetMain(card.Keywords, catalog.GetKeyword, out string main, out _);
        bool hasContest = TcaCardProperties.HasContest(effects.Template);
        bool hasUntriggeredAction = TcaCardProperties.HasUntriggeredAction(effects.Template);

        // 把用得上的已存卡压缩成几个数值参照。功法卡从同 ID 的定义补配套数据。
        var examples = catalog.Cards
            .Where(example => !string.IsNullOrWhiteSpace(example.DisplayName))
            .OrderByDescending(example => (!hasContest || example.Keywords.Contains("Active") || TcaCardProperties.UsesEventTrigger(example, catalog)) &&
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
                    example.Card.DisplayName, example.Card.SizeShape, example.Card.Keywords, example.Card.ManaCost,
                    Cultivation = DescribeCultivation(example.Card, example.Cultivation, catalog)
                }));

        return JsonSerializer.Serialize(new
        {
            Intent = intent,
            Effect = new
            {
                Text = TcaEffectText.Describe(effects, TcaCardProperties.UsesEventTrigger(card, catalog)).Description,
                Modes = stages.Select(stage => stage.Mode.ToString()),
                Slots = stages.Select(stage => stage.Slots.Select(slot => slot.Kind.ToString())),
                effects.Score
            },
            Draft = new
            {
                card.DisplayName, card.SizeShape, card.Rarity, card.ManaCost, card.Keywords,
                Cultivation = DescribeCultivation(card, cultivationDraft, catalog),
                MinimumMaxPointForRewards = cultivationDraft?.Points?.Where(point => point.Type == CultivationPointType.Card)
                    .Select(point => point.Threshold).DefaultIfEmpty().Max()
            },
            Options = new
            {
                BackpackShapes = catalog.BackpackShapes.Select(s => new { Id = s.ID, Name = s.DisplayName, s.Cells, s.CellOverrides }),
                Shapes = catalog.CardShapes.Select(shape =>
                {
                    var even = BackpackCoordinates.GetCells(new(1, 1), shape.Cells);
                    var odd = BackpackCoordinates.GetCells(new(1, 2), shape.Cells);
                    return new
                    {
                        Id = shape.ID, Name = string.IsNullOrWhiteSpace(shape.DisplayName) ? shape.ID : shape.DisplayName,
                        shape.Cells, Width = even.Max(c => c.X) - even.Min(c => c.X) + 1,
                        OddWidth = odd.Max(c => c.X) - odd.Min(c => c.X) + 1, Height = even.Max(c => c.Y) - even.Min(c => c.Y) + 1,
                        EvenRow = even, OddRow = odd.Select(c => new BackpackCell(c.X, c.Y - 1))
                    };
                }),
                Keywords = catalog.KeywordIds.Select(catalog.GetKeyword).OfType<KeywordDefine>()
                    .Select(keyword => new { Id = keyword.ID, keyword.IsMain, keyword.UsesEventTrigger }),
                ManaCostKeys = Enum.GetNames<BaseElementType>().Where(key => ElementType.IsKnownCostKey(key, _ => false))
                    .Concat(catalog.ExtraElements.Select(element => element.ID)).Distinct(StringComparer.Ordinal),
                Rarity = new[] { 0, 1, 2, 3 },
                ScanMode = Enum.GetNames<BackpackScanMode>(),
                PathType = new[] { nameof(PracticePath.Ling), nameof(PracticePath.Wu), nameof(PracticePath.Hun) }
            },
            Examples = examples
        }, PromptJson);
    }

    private static object? DescribeCultivation(CardDefine card, CultivationDefine? data, TemplateCatalog catalog)
    {
        if (data == null) return null;
        string? layoutError = null;
        try
        {
            foreach (var level in data.BackpackLevels.Select(l => l.Level).Prepend(1))
                TemplateCardStore.BuildCultivationLayout(card, data, catalog, level);
        }
        catch (InvalidDataException error) { layoutError = error.Message; }
        return new
        {
            PathType = data.PathType.ToString(), data.RealmLevel, data.MaxPoint, data.Completeness,
            data.BackpackShape, ScanMode = Enum.GetName(data.ScanMode), LayoutError = layoutError
        };
    }
}
