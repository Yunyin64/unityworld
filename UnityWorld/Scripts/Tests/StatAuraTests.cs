using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Tests;

/// <summary>隔离验证光环的运算位置、来源撤销和公式读取。</summary>
internal static class StatAuraTests
{
    internal static void Run()
    {
        var stats = new StatBlock([
            new StatDefine { ID = "ManaDrawCost", DefaultValue = 3, MinValue = 0 },
            new StatDefine { ID = "QiGan", BaseType = StatBaseType.Primary, DefaultValue = 10 },
            new StatDefine { ID = "MpMax", BaseType = StatBaseType.Primary, ExtraBase = "QiGan * 3" }
        ]);
        stats.InitType("Npc");
        stats.AddModifier("ManaDrawCost", StatModifier.Percent(1, "灵修"));
        Check(stats.GetReadOnly("ManaDrawCost") == 6, "灵修基础抽灵");
        stats.AddModifier("ManaDrawCost", StatModifier.Flat(-1, "镇元印"));
        Check(stats.Get("ManaDrawCost") == 4 && stats.GetReadOnly("ManaDrawCost") == 4, "镇元印减一参与灵修倍率");
        stats.RemoveModifiersBySource("镇元印");
        Check(stats.GetReadOnly("ManaDrawCost") == 6, "撤销后恢复原抽灵量");

        stats.AddModifier("MpMax", StatModifier.Percent(1, "上限倍率"));
        Check(stats.Get("MpMax") == 60, "基础上限");
        stats.AddModifier("MpMax", StatModifier.Flat(5, "储灵戒"));
        Check(stats.GetReadOnly("MpMax") == 70 && stats.GetModified("MpMax", _ => 0) == 70 &&
            stats.Get("MpMax") == 70, "储灵戒的五点上限参与倍率");
        stats.AddModifier("QiGan", StatModifier.Flat(1, "感气环"));
        Check(stats.GetModified("MpMax", _ => 0) == 76 && stats.GetReadOnly("MpMax") == 76 &&
            stats.Get("MpMax") == 76, "气感与上限修正共同参与倍率");
        var copy = stats.Snapshot();
        stats.RemoveModifiersBySource("储灵戒");
        var cached = stats.GetFinalCache()["MpMax"];
        Check(stats.GetReadOnly("MpMax") == 66 && copy.GetReadOnly("MpMax") == 76, "副本独立撤销来源");
        Check(Equals(cached, stats.GetFinalCache()["MpMax"]) && stats.Get("MpMax") == 66, "只读不回写，常规读取计入仍在场的光环");

        Check(stats.GetModified("MpMax", id => id == "QiGan" ? 2 : 0) == 78, "公式内的旧 Hook 与光环分别计入");
        stats.RemoveModifiersBySource("感气环");
        Check(stats.GetReadOnly("MpMax") == 72 && stats.Get("MpMax") == 60, "撤下光环后旧 Hook 仅影响观察值");
        Check(stats.GetModified("MpMax", _ => 0) == 60 && stats.GetReadOnly("MpMax") == 60, "清除旧 Hook 结果");

        stats.AddModifier("ManaDrawCost", StatModifier.Flat(-2, "同一来源"));
        stats.AddModifier("ManaDrawCost", StatModifier.Flat(-3, "同一来源"));
        stats.AddModifier("ManaDrawCost", StatModifier.Flat(-2, "另一来源"));
        Check(stats.GetReadOnly("ManaDrawCost") == 0, "同源多项叠加后应用定义下限");
        stats.RemoveModifiersBySource("同一来源");
        Check(stats.GetReadOnly("ManaDrawCost") == 2, "同源整组移除后另一来源仍参与倍率");
    }

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException("光环属性检查失败：" + message);
    }
}
