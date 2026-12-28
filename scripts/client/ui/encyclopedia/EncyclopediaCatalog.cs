using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Xianxia.Client.UI;

/// <summary>随客户端发布的词条。卷和条目的书写顺序就是目录顺序，不要求创建世界。</summary>
internal sealed class EncyclopediaCatalog
{
    internal sealed record Entry(string Name, string Summary, string Question, string Answer, string Example,
        string[] Related, string[]? Aliases = null, Dictionary<string, string>? Facts = null, string? Icon = null)
    {
        internal string Chapter { get; set; } = "";
        internal int Number { get; set; }

        private readonly string title = Normalize(Name);
        private readonly string[] aliases = Aliases?.Select(Normalize).ToArray() ?? [];
        private readonly string content = Normalize(string.Join('\n', Summary, Question, Answer, Example,
            Facts == null ? "" : string.Join('\n', Facts.Select(row => row.Key + " " + row.Value))));

        // 正文提到一次“灵元”的词条不能排在“灵元”本身或它的别名之前。
        internal int Rank(string word)
        {
            if (title == word) return 0;
            if (aliases.Contains(word)) return 1;
            if (title.StartsWith(word, StringComparison.Ordinal)) return 2;
            if (title.Contains(word)) return 3;
            if (aliases.Any(alias => alias.Contains(word))) return 4;
            return content.Contains(word) || Chapter.Contains(word) ? 5 : -1;
        }
    }

    internal Dictionary<string, Entry[]> Chapters { get; }
    internal Dictionary<string, Entry> Entries { get; } = new(StringComparer.Ordinal);

    internal EncyclopediaCatalog()
    {
        const string path = "res://assets/encyclopedia/entries.json";
        Chapters = JsonSerializer.Deserialize<Dictionary<string, Entry[]>>(FileAccess.GetFileAsString(path))!;
        foreach (var (chapter, entries) in Chapters)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                entry.Chapter = chapter;
                entry.Number = i + 1;
                Entries.Add(entry.Name, entry);
            }
        }
        foreach (var entry in Entries.Values)
            foreach (string target in entry.Related)
                if (!Entries.ContainsKey(target))
                    throw new JsonException($"百科「{entry.Name}」引用了不存在的词条「{target}」。");
    }

    private static string Normalize(string value) => value.Normalize(NormalizationForm.FormKC).ToUpperInvariant();

    internal static Entry[] Search(IEnumerable<Entry> source, string query)
    {
        var words = Normalize(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return source.ToArray();

        var matches = new List<(Entry Entry, int Rank)>();
        foreach (var entry in source)
        {
            int score = 0;
            foreach (string word in words)
            {
                int rank = entry.Rank(word);
                if (rank < 0)
                {
                    score = -1;
                    break;
                }
                score += rank;
            }
            if (score >= 0) matches.Add((entry, score));
        }
        return matches.OrderBy(match => match.Rank).Select(match => match.Entry).ToArray();
    }
}
