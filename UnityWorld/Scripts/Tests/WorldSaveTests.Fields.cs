using System.Text.Json;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Save;

namespace UnityWorld.Tests;

public static partial class WorldSaveTests
{
    private static void FieldChanges(string directory)
    {
        var file = NewFile();
        file.Managers["Data"] = new()
        {
            ["Story"] = JsonSerializer.SerializeToElement(new { StoryId = 9007199254740993L, Delay = 12, Removed = 3 }),
            ["Points"] = JsonSerializer.SerializeToElement(new object[] { "12", "1.2e1", 12.0m }),
            ["Speed"] = JsonSerializer.SerializeToElement("12.5"),
            ["TooLarge"] = JsonSerializer.SerializeToElement("1e100"),
            ["Fraction"] = JsonSerializer.SerializeToElement(12.5),
            ["Overflow"] = JsonSerializer.SerializeToElement(2147483648L)
        };

        const string slot = "字段变化";
        SaveMgr.WriteFile(directory, slot, file);
        string path = Path.Combine(directory, slot + ".save.json");
        byte[] original = File.ReadAllBytes(path);
        SaveMgr.WithRecords(SaveMgr.ReadFile(directory, slot), false, () =>
        {
            var story = SaveMgr.Read<BehaviorStoryEntry>("Data", "Story");
            Check(story.StoryId == "9007199254740993" && story.Delay == 12f && story.Chance == 1f && story.StoryTags.Count == 0,
                "整数可转文本或浮点，忽略已删除字段，缺少的新字段沿用构造初值");
            Check(SaveMgr.Read<int[]>("Data", "Points").SequenceEqual([12, 12, 12]), "整数值兼容数字字符串、小数和指数写法");
            Check(SaveMgr.Read<float>("Data", "Speed") == 12.5f, "带小数的数字文本可以转为浮点数");
            Reject<InvalidDataException>(() => SaveMgr.Read<float>("Data", "TooLarge"));
            foreach (string key in new[] { "Fraction", "Overflow" })
                Check(Reject<InvalidDataException>(() => SaveMgr.Read<int>("Data", key)).Message.Contains($"Data.{key}"),
                    "小数部分或越界值不能静默丢弃");
        });
        Check(File.ReadAllBytes(path).SequenceEqual(original), "读档不改写原文件");
    }
}
