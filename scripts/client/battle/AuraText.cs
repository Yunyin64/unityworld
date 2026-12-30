using System.Linq;
using UnityWorld.Core;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Battle;

// 回放只读当时的数值，不依赖当前世界或卡牌脚本。
internal static class AuraText
{
    internal static string Describe(StageAuraValue aura)
    {
        string condition = aura.BelowHalf is { } threshold
            ? $"{(threshold.Domain == "Self" ? "自身" : "对手")} {threshold.Resource} 低于一半" : "";
        if (aura.RequiresActivation) condition = condition.Length == 0 ? "法宝激活" : $"法宝激活且{condition}";
        var effects = aura.Effects.Select(e => $"持续获得 {e.Amount} 点{e.Name}");
        var stats = aura.Stats.Select(s =>
        {
            string name = s.StatId == "ManaDrawCost" ? "基础灵元抽取数" : s.Name;
            return s.Type == ModifierType.Percent
                ? $"{name} {s.Value:+0.##%;-0.##%;0%}"
                : $"{name} {s.Value:+0.##;-0.##;0}";
        });
        return (condition.Length == 0 ? "" : condition + "时，") + string.Join("，", effects.Concat(stats));
    }
}
