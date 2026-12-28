using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

/// <summary>从正式加载器、世界 API 和答复入口检查叙事，不依赖游戏窗口。</summary>
public static partial class StoryOptionTests
{
    private static int assertions;

    /// <summary>独立运行叙事配置及触发用例。</summary>
    public static void Run()
    {
        assertions = 0;
        LogMgr.MinLevel = LogLevel.Warn;
        var fixture = Directory.CreateTempSubdirectory("UnityWorldStory-");
        try
        {
            var logger = new LogMgr(0);
            logger.Init();
            try { Definitions(fixture.FullName); }
            finally { logger.End(); }

            var data = WriteFixture(fixture.FullName);
            StoryPrompt old;
            try
            {
                WorldMgr.Initialize(12345, fixture.FullName);
                WorldMgr.Start();
                ScriptContract(data, fixture.FullName);
                MixedEffects();
                Execution();
                StoryQueue();
                PoolAndPeriod();
                IndependentEncounters();
                BattleTriggers();
                old = BattleHandoff();
            }
            finally { WorldMgr.End(); }
            try
            {
                WorldMgr.Initialize(12345, fixture.FullName);
                WorldMgr.Start();
                FreshWorld(old);
            }
            finally { WorldMgr.End(); }
        }
        finally { fixture.Delete(true); }
        Console.WriteLine($"STORY_OPTION_OK assertions={assertions}");
    }

    private static void Check(bool passed, string reason)
    {
        assertions++;
        if (!passed) throw new InvalidOperationException("叙事断言失败：" + reason);
    }

    private static void Fails(Action action, params string[] diagnostic)
    {
        try { action(); }
        catch (Exception ex)
        {
            // NLua 的 ToString 只展示 Lua 位置，非法 API 名和类型保留在内部异常。
            var details = ex.ToString();
            for (var cause = ex.InnerException; cause != null; cause = cause.InnerException)
                details += Environment.NewLine + cause;
            Check(diagnostic.All(word => details.Contains(word, StringComparison.Ordinal)),
                $"报错应包含 {string.Join("、", diagnostic)}，实际为 {details}");
            return;
        }
        throw new InvalidOperationException("应当报错：" + string.Join("、", diagnostic));
    }

    private static void Definitions(string root)
    {
        var stories = new StoryDefineMgr(Directory.CreateDirectory(Path.Combine(root, "Story")).FullName);
        var chapter = Directory.CreateDirectory(Path.Combine(stories.DataDir, "Sun", "Shard"));
        var storyFile = Path.Combine(chapter.FullName, "cases.json");
        var optionFile = Path.Combine(stories.DataDir, "buttons.json");
        File.WriteAllText(Path.Combine(chapter.FullName, "notes.json.draft"), "不是正式定义");
        const string mixed = """
            [
                {"Type":"Story","ID":"show","IsHide":false,"Title":"抉择","Text":"山口","OptionIds":["a","b","a","gone"]},
                {"Type":"Option","ID":"a","Text":"甲"},
                {"Type":"Story","ID":"hidden"}
            ]
            """;
        File.WriteAllText(storyFile, mixed);
        File.WriteAllText(optionFile, """
            [
                {"Type":"Option","ID":"b","Text":"乙","StoryIds":["show","missing"]},
                {"Type":"Option","ID":"c","Text":"丙","StoryIds":["show","hidden"]}
            ]
            """);
        for (int build = 0; build < 2; build++)
        {
            stories.Load();
            Check(stories.GetAll().Count() == 2 && stories.GetAllOptions().Count() == 3 &&
                stories.Get("a") == null && stories.GetOption("show") == null, "同文件混写，按 Type 分别查询");
            Check(stories.Get("show").MergedOptionIds.SequenceEqual(["a", "b", "c"]), "先正向再反向，去重且跳过失效引用");
            Check(stories.Get("hidden").IsHide && stories.Get("hidden").MergedOptionIds.SequenceEqual(["c"]),
                "隐形事件允许无文字，反向注入可指向两条故事");
        }
        string log = LogMgr.DumpHistory();
        Check(log.Contains("show") && log.Contains("gone") && log.Contains("missing"), "孤立引用给出双方 ID");
        Check(stories.GetOption("a").Text == "甲" &&
            stories.Get("show").ScriptPath == Path.Combine(chapter.FullName, "Lua", "show.lua") &&
            stories.GetOption("b").ScriptPath == Path.Combine(stories.DataDir, "Lua", "b.lua"),
            "跨目录引用时，各自按定义文件的位置寻找脚本");
        stories.Load(storyFile);
        Check(stories.GetOption("b") == null && stories.Get("show").MergedOptionIds.SequenceEqual(["a"]),
            "只重新加载一个文件时，旧选项不残留");

        void RejectDefinition(string json, params string[] diagnostic)
        {
            File.WriteAllText(storyFile, json);
            Fails(stories.Load, ["cases.json", .. diagnostic]);
        }
        RejectDefinition("""[{"ID":"missing_type"}]""");
        RejectDefinition("""[{"Type":"UnknownType","ID":"unknown"}]""", "UnknownType");
        RejectDefinition("""[{"Type":"Story"}]""", "ID");
        RejectDefinition("""[{"Type":"Story","ID":"dup"},{"Type":"Story","ID":"dup"}]""", "dup");
        RejectDefinition("""[{"Type":"Story","ID":"shown","IsHide":false,"Text":"标题呢"}]""", "Title");
        RejectDefinition("""[{"Type":"Story","ID":"shown","IsHide":false,"Title":"正文呢"}]""", "Text");
        RejectDefinition("""[{"Type":"Story","ID":"missing_target","Triggers":[{"Event":"OnBattleVictory"}]}]""", "StoryId");
        RejectDefinition("""[{"Type":"Story","ID":"bad_trigger","Triggers":[{"Event":"notice","StoryId":"hidden","Actions":[]}]}]""", "Actions");
        File.WriteAllText(storyFile, """[{"Type":"Story","ID":"missing","Triggers":[{"Event":"notice","StoryId":"unknown_target"}]}]""");
        Fails(stories.Load, nameof(KeyNotFoundException), "unknown_target");
        File.WriteAllText(storyFile, """
            [{"Type":"Story","ID":"duplicate","Triggers":[
                {"Event":"notice","StoryId":"duplicate"},{"Event":"NOTICE","StoryId":"duplicate"}]}]
            """);
        Fails(stories.Load, nameof(ArgumentException), "NOTICE");
        foreach (var field in new[] { "Effects", "effects", "LuaScript" })
            RejectDefinition($$"""[{"Type":"Story","{{field}}":[],"ID":"legacy"}]""", "legacy", field);
        File.WriteAllText(storyFile, """[{"Type":"Option","ID":"duplicate_button","Text":"甲"}]""");
        File.WriteAllText(optionFile, """[{"Type":"Option","ID":"duplicate_button","Text":"跨文件重号"}]""");
        Fails(stories.Load, "buttons.json", "duplicate_button");
        File.WriteAllText(storyFile, mixed);
        File.WriteAllText(optionFile, """[{"Type":"Option","ID":"blank","Text":" "}]""");
        Fails(stories.Load, "buttons.json", "blank", "Text");
        File.WriteAllText(optionFile, """[{"Type":"Option","ID":"button","Title":"错误","Text":"甲"}]""");
        Fails(stories.Load, "buttons.json", "button", "Title");
    }
}
