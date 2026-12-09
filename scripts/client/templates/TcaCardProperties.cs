using System.IO;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Templates;

/// <summary>保存样本与 AI 填表共用的卡牌和效果相容规则。</summary>
internal static class TcaCardProperties
{
    internal static bool HasContest(TcaTemplate template) =>
        template.Effects.Any(effect => effect.Slots.Any(slot => slot.Kind == APIType.Contest));

    internal static bool HasUntriggeredAction(TcaTemplate template) =>
        template.Effects.Any(effect => effect.Slots.Count > 0 &&
            effect.Slots[0].Kind != APIType.Trigger && effect.Slots[^1].Kind == APIType.Action);

    internal static void AddFieldAuraKeyword(CardDefine card, TcaTemplate template)
    {
        if (card.Keywords.Contains("Active") && !card.Keywords.Contains("SubPassive") &&
            template.Effects.Any(effect => effect.Slots.Any(slot => slot.Kind == APIType.Aura)))
            card.Keywords.Add("SubPassive");
    }

    internal static void Prepare(CardDefine card, TcaTemplate template, TemplateCatalog catalog)
    {
        AddFieldAuraKeyword(card, template);
        if (card.Keywords.Contains("Passive") && HasUntriggeredAction(template))
            throw new InvalidDataException("被动卡的动作段需要选择触发，例如战斗开始时。");
        if (HasContest(template))
        {
            if (!card.Keywords.Contains("Active"))
                throw new InvalidDataException("带拼点的卡需要选择 Active 主关键词。");
            if (!card.Keywords.Contains("Contest")) card.Keywords.Add("Contest");
        }
        string? error = CardLibraryQuery.UnavailableReason(card, catalog);
        if (error != null) throw new InvalidDataException(error);
    }
}
