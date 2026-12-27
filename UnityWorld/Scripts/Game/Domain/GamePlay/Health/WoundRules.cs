namespace UnityWorld.Game.Domain
{
    /// <summary>伤害来源对应的正式伤势定义，供健康玩法初始化和选伤共用。</summary>
    internal static class WoundRules
    {
        internal const string Severe = "card_wound_severe";

        internal static string Elemental(ElementType element) =>
            $"card_wound_{element.Kind.ToString().ToLowerInvariant()}";

        internal static string Physical(DamageType type) => type switch
        {
            DamageType.Ci => "card_wound_stab",
            DamageType.Da => "card_wound_crush",
            DamageType.SheJi => "card_wound_pierce",
            // 斩击以及未指定类型的直接伤害留下普通伤口。
            _ => "card_wound_slash"
        };
    }
}
