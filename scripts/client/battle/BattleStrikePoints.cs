using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using UnityWorld.Game.Domain.Combat;

namespace Xianxia.Client.Battle;

/// <summary>从已有战斗记录提取减伤前的点数，用于客户端直击卡面。</summary>
internal static class BattleStrikePoints
{
    private static readonly Regex ShotTrace = new(
        @"^Tick=[0-9]+ Npc=(?<source>-?[0-9]+) Round=[0-9]+ Row=[0-9]+ +射击: (?<card>.*?)\|SheJi\|[^|]+\|(?<points>[0-9]+) → \[(?<target>.*)\]$",
        RegexOptions.CultureInvariant);

    internal static IReadOnlyDictionary<long, int>? Capture(BattleSnapshot snapshot,
        IReadOnlyList<CombatPresentationEvent> events, IEnumerable<string> trace)
    {
        var strikes = events.Where(BattlePresentationPlayer.IsDirectStrike).ToArray();
        if (strikes.Length == 0) return null;

        var values = new Dictionary<long, int>();
        var taken = events.Where(e => e.Pending is { Entered: false, Reason: "Taken" } && e.ActionId.HasValue)
            .ToLookup(e => e.ActionId);
        foreach (var strike in strikes.Where(e => e.Damage!.DamageType != "SheJi"))
        {
            var damage = strike.Damage!;
            var sourceCard = damage.SourceCard ?? strike.Card;
            var pending = taken[strike.ActionId].LastOrDefault(e => e.Sequence < strike.Sequence &&
                e.NpcId == damage.SourceNpcId && e.Card?.Id == sourceCard?.Id && e.Pending!.ContestType == damage.DamageType);
            if (pending != null) values.Add(strike.Sequence, pending.Pending!.Value);
        }

        var shots = strikes.Where(e => e.Damage!.DamageType == "SheJi").ToArray();
        if (shots.Length > 0) CaptureShots(snapshot, shots, trace, values);
        return values.Count == 0 ? null : new ReadOnlyDictionary<long, int>(values);
    }

    private static void CaptureShots(BattleSnapshot snapshot, CombatPresentationEvent[] shots,
        IEnumerable<string> trace, Dictionary<long, int> values)
    {
        // 射击跳过待发槽。现有战报在入伤害队列前记录射手、卡、目标和出手点数。
        var logged = trace.Select(line => ShotTrace.Match(line)).Where(match => match.Success)
            .Select(match => (Source: match.Groups["source"].Value, Card: match.Groups["card"].Value,
                Target: match.Groups["target"].Value, Points: match.Groups["points"].Value))
            .ToLookup(shot => (shot.Source, shot.Card, shot.Target), shot => shot.Points);
        var targets = snapshot.Participants.ToDictionary(npc => npc.Id, npc => npc.Name);
        foreach (var group in shots.GroupBy(shot => (
            Source: shot.Damage!.SourceNpcId!.Value.ToString(CultureInfo.InvariantCulture),
            Card: (shot.Damage.SourceCard ?? shot.Card)?.Name,
            Target: targets.GetValueOrDefault(shot.Damage.TargetNpcId))))
        {
            if (group.Key.Card == null || group.Key.Target == null) continue;
            // 同一射手的发牌顺序按动作编号恢复。伤害的事件序号可能按受击者重排。
            var ordered = group.OrderBy(shot => shot.ActionId).ToArray();
            var points = logged[(group.Key.Source, group.Key.Card, group.Key.Target)].ToArray();
            if (points.Length != ordered.Length || ordered.Select(shot => shot.ActionId).Distinct().Count() != ordered.Length)
                continue;
            for (int i = 0; i < points.Length; i++)
                if (int.TryParse(points[i], NumberStyles.None, CultureInfo.InvariantCulture, out int value))
                    values.Add(ordered[i].Sequence, value);
        }
    }
}
