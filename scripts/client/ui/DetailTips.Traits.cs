using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

public partial class DetailTips
{
    private static readonly string[] TraitRanks = ["", "白", "绿", "蓝", "紫", "红"];
    private static readonly Color[] TraitInks = [UiPalette.Get("status.selection"), UiPalette.Get("rank.common"), UiPalette.Get("rank.uncommon"), UiPalette.Get("rank.rare"), UiPalette.Get("rank.epic"), UiPalette.Get("rank.legend")];

    /// <summary>为一项特质绑定悬停，保留父级站位的点击和滚动行为。</summary>
    public static void BindTrait(Control source, TraitDefine trait, bool fromEra = false)
    {
        if (source.MouseFilter == Control.MouseFilterEnum.Ignore) source.MouseFilter = Control.MouseFilterEnum.Pass;
        source.TooltipText = "";
        source.MouseEntered += () => ShowInfo(source, trait.ID, TraitInfo(trait, fromEra));
    }

    // 大池单份仍可另有时代加赠。上一代入门的加赠份额也算在世。
    internal static bool IsUnique(TraitDefine trait) => trait.WorldCount == 1 &&
        TalentMgr.Instance?.BonusStock.Any(x => x.Trait == trait && (x.Pending > 0 || x.Recruited > 0)) != true;

    // 角色面板、来源提示与词条效果统一用玩家能读懂的属性名。
    internal static string TraitStatName(string key) => key switch
    {
        "HpMax" => "生命上限", "MpMax" => "灵力上限", "HpZeroRecoverRate" => "濒危回复",
        _ => StatDefineMgr.Instance?.Get(key)?.DisplayName ?? key
    };

    internal static string TraitAmount(TraitModifierData mod) => StatAmount(mod.StatId,
        string.Equals(mod.Type, "percent", StringComparison.OrdinalIgnoreCase) ? ModifierType.Percent : ModifierType.Flat,
        mod.Value);

    // 特质和功法共用属性名称和单位。回复比例的固定增减按百分点显示。
    internal static string StatAmount(string statId, ModifierType type, float value, string? displayName = null)
    {
        string name = displayName ?? TraitStatName(statId);
        bool ratio = statId == "HpZeroRecoverRate";
        string target = ratio ? $"{value * 100:0.##}%" : $"{value:0.##}";
        return type switch
        {
            ModifierType.Percent => $"{name} {value * 100:+0.##;-0.##;0}%",
            ModifierType.Override => $"{name} 设为 {target}",
            ModifierType.ClampMin => $"{name} 最低 {target}",
            ModifierType.ClampMax => $"{name} 最高 {target}",
            _ when ratio => $"{name} {value * 100:+0.##;-0.##;0} 个百分点",
            _ => $"{name} {value:+0.##;-0.##;0}"
        };
    }

    private static InfoTipData TraitInfo(TraitDefine trait, bool fromEra)
    {
        int rank = Math.Clamp((int)trait.Numbers.GetValueOrDefault("Rarity"), 0, 5);
        string caption = trait.Category switch
        {
            "personality" => "性格",
            "practice_path" => "道途",
            _ => TraitRanks[rank]
        };
        string source = fromEra ? "时代加赠" : IsUnique(trait) ? "世间唯一" : "";
        if (source.Length > 0) caption = caption.Length == 0 ? source : $"{caption} · {source}";
        var values = trait.StatModifiers.Select(mod =>
            (TraitAmount(mod), mod.Value < 0 ? UiPalette.Get("status.errorLight") : UiPalette.Get("status.successLight"))).ToList();
        if (trait.DurationWeeks > 0) values.Add(($"持续 {trait.DurationWeeks} 周", UiPalette.Get("status.selection")));
        var cards = new List<string>();
        foreach (string id in trait.Cards)
        {
            var card = CardDefineMgr.Instance.Get(id);
            if (card == null) continue;
            string cost = card.GetSize(ShapeDefineMgr.Instance.Get) is int size ? $"　{size} SP" : "";
            cards.Add($"附带《{card.DisplayName}》{cost}\n{card.Desc}".TrimEnd());
        }
        return new InfoTipData(trait.DisplayName, string.Join("\n\n", cards), caption, trait.Description, TraitInks[rank])
        {
            Values = values
        };
    }
}
