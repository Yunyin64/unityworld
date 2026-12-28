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

    internal static bool UsesEventTrigger(CardDefine card, TemplateCatalog catalog) =>
        card.Keywords.Any(id => catalog.GetKeyword(id) is { IsMain: true, UsesEventTrigger: true });

    internal static void AddFieldAuraKeyword(CardDefine card, TcaTemplate template, TemplateCatalog catalog)
    {
        if ((card.Keywords.Contains("Active") || UsesEventTrigger(card, catalog)) && !card.Keywords.Contains("SubPassive") &&
            template.Effects.Any(effect => effect.Slots.Any(slot => slot.Kind == APIType.Aura)))
            card.Keywords.Add("SubPassive");
    }

    internal static void Prepare(CardDefine card, TcaTemplate template, TemplateCatalog catalog)
    {
        bool responds = UsesEventTrigger(card, catalog);
        if (responds && TcaEffectMgr.EventActivationIssue(template) is { } issue)
            throw new InvalidDataException(issue);
        if (template.Effects.Any(e => e.Slots.Any(s => s.TemplateId == "cond_this_card_filled") &&
            e.Slots[0].Parameters.TryGetValue("Subject", out var subject) && subject.GetString() != "Self"))
            throw new InvalidDataException("本卡充满时的充入对象请选择自己。");
        AddFieldAuraKeyword(card, template, catalog);
        if (card.Keywords.Contains("Passive") && HasUntriggeredAction(template))
            throw new InvalidDataException("被动卡的动作段需要选择触发，例如战斗开始时。");
        if (HasContest(template))
        {
            if (!responds && template.Effects.Any(e => e.Slots[0].Kind == APIType.Trigger && e.Slots[^1].Kind == APIType.Contest))
                throw new InvalidDataException("事件触发的拼点段需要选择响应主关键词。");
            if (!card.Keywords.Contains("Active") && !responds)
                throw new InvalidDataException("带拼点的卡需要选择主动或响应主关键词。");
            if (!card.Keywords.Contains("Contest")) card.Keywords.Add("Contest");
        }
        string? error = CardLibraryQuery.UnavailableReason(card, catalog);
        if (error != null) throw new InvalidDataException(error);
    }
}
