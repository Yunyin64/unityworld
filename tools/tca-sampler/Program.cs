using System.Globalization;
using System.Text;
using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Domain;
using Xianxia.Client.Templates;

Console.OutputEncoding = Encoding.UTF8;
const string usage = "用法：tca-sampler --data-root UnityWorld --count 3 --seed 715 或 --generate-cost 3 --output <新目录>";
if (args.Any(arg => arg is "--help" or "-h")) { Console.WriteLine(usage); return 0; }
int count = 3, seed = 715;
string root = Directory.Exists("UnityWorld/Data") ? "UnityWorld" : ".";
try
{
    if (args.Length == 4 && args[0] == "--generate-cost" && args[2] == "--output" &&
        int.TryParse(args[1], out int costTotal) && costTotal > 0)
    {
        var rows = TcaCostCatalog.GeneratePatterns(costTotal).Select(row => JsonSerializer.Serialize(new
        {
            row.ID, row.Specified, row.Generic, row.Enabled, row.Weight, row.Score
        })).ToArray();
        string target = Path.Combine(Directory.CreateDirectory(args[3]).FullName, $"Cost{costTotal}.json");
        // 生成器只提供新表，已有文件可能包含手调权重和评分。
        using var output = new StreamWriter(File.Open(target, FileMode.CreateNew, FileAccess.Write));
        output.WriteLine("[");
        output.WriteLine("    " + string.Join(",\n    ", rows));
        output.WriteLine("]");
        Console.WriteLine($"{target} · {rows.Length} 行");
        return 0;
    }
    for (int i = 0; i < args.Length; i += 2)
    {
        if (i + 1 == args.Length) throw new ArgumentException($"缺少 {args[i]} 的值。{usage}");
        string value = args[i + 1];
        switch (args[i])
        {
            case "--data-root": root = value; break;
            case "--count" when int.TryParse(value, out count) && count >= 0: break;
            case "--seed" when int.TryParse(value, out seed): break;
            default: throw new ArgumentException($"无效参数 {args[i]} {value}。{usage}");
        }
    }

    LogMgr.MinLevel = LogLevel.Error;
    var manager = new TcaEffectMgr(root);
    var results = manager.Draw(count, new Rng(seed));
    Console.WriteLine($"种子 {seed} · 抽取 {count} 张");
    var modes = new SortedDictionary<string, int>(StringComparer.Ordinal);
    var gaps = new SortedDictionary<string, int>(StringComparer.Ordinal);
    int complete = 0;
    for (int i = 0; i < results.Count; i++)
    {
        var result = results[i];
        string mode = string.Join("。", result.Template.Effects.Select(effect => string.Join(" → ", effect.Slots.Select(slot => slot.Kind))));
        if (mode.Length == 0) mode = "未抽到模式";
        modes[mode] = modes.GetValueOrDefault(mode) + 1;
        string score = result.Score?.ToString("G", CultureInfo.InvariantCulture) ?? "待补";
        Console.WriteLine($"[{i + 1}] {mode} · 当前分 {score}\n{TcaEffectText.Describe(result).Description}");
        if (result.Complete) { complete++; continue; }
        string? first = null;
        for (int row = 0; row < result.SlotResults.Length; row++)
        for (int column = 0; column < result.SlotResults[row].Length; column++)
        {
            var slot = result.SlotResults[row][column];
            if (slot.Message.Length == 0) continue;
            string location = $"第 {row + 1} 段第 {column + 1} 槽 {slot.Kind}";
            Console.WriteLine($"  {location} · {slot.Message}");
            first ??= location;
        }
        first ??= "模式";
        gaps[first] = gaps.GetValueOrDefault(first) + 1;
    }
    Console.WriteLine($"完整 {complete} 张，待补 {count - complete} 张");
    foreach (var (mode, total) in modes) Console.WriteLine($"模式 {mode} · {total} 张");
    foreach (var (slot, total) in gaps) Console.WriteLine($"首个缺口 {slot} · {total} 张");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
