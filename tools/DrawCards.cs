using System;
using System.Linq;
using System.Reflection;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Tag;

public static class DrawCards
{
    // 直接调用已编译的游戏抽选函数。它是 internal，外部工具只在这里绑定一次。
    private static readonly MethodInfo Draw = typeof(GongFaSystemReward)
        .GetMethod("DrawCandidates", BindingFlags.NonPublic | BindingFlags.Static);

    public static CardDefine[] ByTag(params string[] tags)
    {
        var cards = CardDefineMgr.Instance;
        var pool = cards.GetAll().ToDictionary(card => card.ID, card => card.Tags ?? []);
        var matches = new TagMgr().Match(tags.ToList(), pool, TagMatchType.Strict, 0);
        var ids = matches.Keys.Order(StringComparer.Ordinal).ToArray();
        var soul = new SoulData(new Rng().Range(1, int.MaxValue));
        var hand = (string[])Draw.Invoke(null, new object[] { ids, Array.Empty<Card>(), soul, 3 });
        return hand.Select(cards.Get).ToArray();
    }
}
