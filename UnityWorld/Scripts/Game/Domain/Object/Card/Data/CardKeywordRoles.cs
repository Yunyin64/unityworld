using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain;

/// <summary>按当前玩法词表校验一张卡的主词。</summary>
public static class CardKeywordRoles
{
    /// <summary>从调用方的定义目录找出唯一主词 ID，缺失或冲突时返回错误。</summary>
    public static bool TryGetMain(IEnumerable<string>? keywords, Func<string, KeywordDefine?> getKeyword,
        out string main, out string error)
    {
        main = "";
        foreach (var keyword in keywords ?? [])
        {
            if (string.IsNullOrEmpty(keyword) || getKeyword(keyword)?.IsMain != true) continue;
            if (main.Length > 0 && main != keyword)
            {
                error = $"Main Keyword 冲突：{main}、{keyword}。每张卡必须恰好有一个 Main。";
                main = "";
                return false;
            }
            main = keyword;
        }

        error = main.Length > 0 ? "" : "缺少 Main Keyword。每张卡必须恰好有一个 Main。";
        return main.Length > 0;
    }

    /// <summary>取得世界目录中的唯一主词 ID，无效时报出卡牌定义编号。</summary>
    internal static string RequireMain(IEnumerable<string>? keywords, string? defineId = null)
    {
        if (TryGetMain(keywords, GameDataMgr.Instance.Keywords.Get, out var main, out var error)) return main;
        throw new InvalidOperationException(defineId == null ? error : $"卡 {defineId} {error}");
    }
}
