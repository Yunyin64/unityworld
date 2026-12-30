using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.World;

namespace Xianxia.Client.Battle;

/// <summary>每次提交只投影一次；保留历史参考，当前上限通过隔离的核心只读入口求值。</summary>
internal sealed class BattleSnapshotProjector
{
    private readonly Dictionary<int, (float? Hp, float? Mp, float? Sp, BattleActorLook? Appearance)> _initialReferences = new();
    private readonly Dictionary<int, BackpackSnapshot> layouts = new();
    private int traceOffset;
    private long lastSequence;

    public void CaptureInitial(Stage scene)
    {
        traceOffset = 0;
        lastSequence = 0;
        _initialReferences.Clear();
        layouts.Clear();
        foreach (var npc in scene.GetParticipants().Values)
        {
            var cache = npc.Stats.GetFinalCache();
            _initialReferences[npc.Id] = (Existing(cache, "HpMax"), Existing(cache, "MpMax"), Existing(cache, "SpMax"),
                BattleActorLook.FromData(npc.Owner.AppearanceData));
        }
    }

    // 正式回放和观察器按同一规则锁定主视角、当时的目标和双方值副本。
    internal BattleSnapshot CopyCombat(CombatStage stage, int playerId, IReadOnlyList<int>? order,
        BattleResultSnapshot? result, string? diagnostic)
    {
        var combatants = stage.GetCombatants();
        var player = combatants[playerId];
        var target = player.IsActive ? player.GetTarget() : null;
        return new(stage.CurrentTick, WorldTime.CurrentTick, stage.TicksPerRow, stage.IsFinished,
            Array.AsReadOnly(combatants.Values.OrderBy(n => n.Id).Select(CopyNpc).ToArray()), result, diagnostic)
        {
            MainPlayerId = playerId,
            CurrentTargetId = target is { IsActive: true } && combatants.ContainsKey(target.Id) ? target.Id : null,
            CombatSeed = stage.Soul.Guid,
            ParticipantOrder = order
        };
    }

    internal BattlePresentationFrame TakeCombatFrame(CombatStage stage, BattleSnapshot snapshot, string sessionId)
    {
        var events = stage.DrainPresentationEvents();
        var trace = stage.TraceLog;
        var points = BattleStrikePoints.Capture(snapshot, events, trace.Skip(traceOffset));
        traceOffset = trace.Count;
        var first = events.Count == 0 ? lastSequence : events[0].Sequence;
        if (events.Count != 0) lastSequence = events[^1].Sequence;
        return new BattlePresentationFrame(BattlePresentationFrame.CurrentSchemaVersion, sessionId,
            snapshot.Tick, snapshot.Tick == 0, snapshot, events, first, lastSequence) { StrikePoints = points };
    }
    // 布局整场不变。只复制一次纯值和只读集合，刷新时不再查询功法或重排格序。
    private static BackpackSnapshot CopyLayout(StageNpc npc)
    {
        var pack = npc.Backpack;
        var batches = ReadOnly(pack.ScanBatches.Select(batch => batch with { Cells = ReadOnly(batch.Cells) }));
        var cells = batches.SelectMany(b => b.Cells).OrderBy(c => c.Y).ThenBy(c => c.X).ToArray();
        var valid = ReadOnly(cells.Select(c => new CellSnapshot(c.X, c.Y)));
        var equipment = ReadOnly(valid.Where((_, i) => cells[i].IsEquipCell));
        var expansion = ReadOnly(valid.Where((_, i) => cells[i].IsExpansionCell));
        CellSnapshot? center = null;
        if (batches[0].Mode == BackpackScanMode.Outward)
        {
            var point = pack.GetCardPosition(pack.MainCardId)!.Value;
            center = new(point.X - 1, point.Y - 1);
        }
        return new(pack.Width, pack.Height, pack.Capacity, pack.MainCardId, 0, 1, 0, 0, 0, valid, [])
        {
            MainOrigin = new(pack.MainOrigin.X, pack.MainOrigin.Y),
            MainGongFaLevel = pack.MainGongFaLevel,
            ScanBatches = batches,
            ScanCenter = center,
            EquipmentCells = equipment.Count == 0 ? null : equipment,
            ExpansionCells = expansion.Count == 0 ? null : expansion
        };
    }

    public NpcSnapshot CopyNpc(StageNpc npc)
    {
        var pack = npc.Backpack;
        if (!layouts.TryGetValue(npc.Id, out var layout)) layouts[npc.Id] = layout = CopyLayout(npc);
        var backpack = layout with
        {
            BatchIndex = pack.BatchIndex, Round = pack.Round, ScanProgress = pack.ScanProgress,
            HasteTicks = pack.HasteTicks, SlowTicks = pack.SlowTicks, StunTicks = pack.StunTicks,
            ManaDust = ReadOnly(layout.ValidCells.Where(c => pack.HasManaDust(new(c.X, c.Y)))),
            Mana = ReadOnly(pack.Mana.Where(p => !p.Value.Equals(ElementType.Dust)).OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X)
                .Select(p => new ManaSnapshot(p.Key.X, p.Key.Y, p.Value.ToString())))
        };
        var cards = ReadOnly(npc.GetField().OrderBy(c => c.Id).Select(card =>
        {
            if (!pack.Placements.ContainsKey(card.Id))
                throw new InvalidOperationException($"战斗卡实例 {card.Id}:{card.DefineId} 缺少背包布局，观察器不能补造位置。");
            // 坐标始终取自本场背包，不从世界卡或卡属性中推导位置。
            var cells = ReadOnly(pack.GetCardCells(card.Id).Select(c => new CellSnapshot(c.X, c.Y)));
            var rotation = pack.GetCardRotation(card.Id)!.Value;
            var phase = card.Phase.ToString();
            var equipmentId = npc.GetStageEquipmentId(card);
            return new CardSnapshot(card.Id, card.DefineId, card.DisplayName, card.BaseData.Size, phase,
                card.IsFrozen, card.UseCount, card.ApplyCount, card.IsMainCard(),
                card.IsWound, cells, ReadOnly(card.AssignedElements.Select(e => e.ToString())),
                ReadOnly(card.BaseData.ManaCost.OrderBy(p => p.Key.ToString(), StringComparer.Ordinal)
                    .Select(p => new ElementAmount(p.Key.ToString(), p.Value))))
            {
                Center = pack.GetCardPosition(card.Id) is { } p ? new(p.X - 1, p.Y - 1) : null,
                Rotation = (int)rotation,
                Shape = ReadOnly(BackpackCoordinates.Rotate(card.BaseData.Shape, card.BaseData.Shape, rotation)),
                IsEquipped = pack.IsEquipped(card.Id),
                IsVital = card.IsVitalCard(),
                Keywords = ReadOnly(card.GetKeywords()),
                AmmoRemaining = card.CurrentAmount >= 0 ? card.CurrentAmount : null,
                AmmoCapacity = card.ReadAmmoCapacity(),
                EquipmentId = equipmentId,
                Equipment = equipmentId is int id ? npc.ReadPresentationEquipment(id) : null,
                Stack = card.IsItem ? card.GetStack() : 0,
                GongFaPoints = card.GongFaPoints,
                GongFaStats = card.GongFaStatModifiers is { Count: > 0 } modifiers ? modifiers : null
            };
        }));
        var buffs = ReadOnly(npc.GetAllModifiers().OrderBy(m => m.ObservationId).Select(CopyBuff));
        _initialReferences.TryGetValue(npc.Id, out var reference);
        var pending = npc.PendingSlot;
        var snapshot = new NpcSnapshot(npc.Id, npc.GetName(), npc.Team.ToString(), npc.Status.ToString(), npc.GetHp(), npc.GetMp(),
            npc.GetSp(), npc.ShieldValue, reference.Hp, reference.Mp, reference.Sp, backpack, cards, buffs,
            pending == null ? null : new(pending.SourceCard.Id, pending.SourceCard.DefineId,
                pending.SourceCard.DisplayName, pending.ContestType.ToString(), pending.FinalValue, pending.Element.ToString()))
        {
            Appearance = reference.Appearance?.Copy(),
            NpcType = npc.Owner.GetNpcType().ToString()
        };
        try
        {
            return snapshot with
            {
                HpMax = ReadMax(npc, "HpMax"),
                MpMax = ReadMax(npc, "MpMax"),
                SpMax = ReadMax(npc, "SpMax")
            };
        }
        catch (Exception ex) { return snapshot with { StatReadError = ex.Message }; }
    }

    private static int ReadMax(StageNpc npc, string key)
    {
        var value = npc.Stats.GetReadOnly(key, float.NaN);
        if (!float.IsFinite(value)) throw new InvalidOperationException($"{key} 上限不可用。");
        return checked((int)value);
    }

    private static float? Existing(Dictionary<string, object> cache, string key) =>
        cache.TryGetValue(key, out var value) && value is float number && float.IsFinite(number) ? number : null;

    internal static BuffSnapshot CopyBuff(StageNpcModifier buff) => CopyBuff(StageBuffValue.From(buff));

    internal static BuffSnapshot CopyBuff(StageBuffValue buff) => new(buff.Id, buff.DefineId, buff.Name,
        buff.Stacks, buff.Duration, buff.RemainingTime, buff.ExpirePolicy)
    {
        ObservationId = buff.ObservationId,
        Desc = buff.Aura is { } aura ? AuraText.Describe(aura) : buff.Desc,
        SourceCardId = buff.SourceCardId,
        SourceCardDefineId = buff.SourceCardDefineId,
        RemainingRounds = buff.RemainingRounds
    };

    private static IReadOnlyList<T> ReadOnly<T>(IEnumerable<T> values) => Array.AsReadOnly(values.ToArray());
    public static BattleResultSnapshot CopyResult(CombatResult result) => new(
        result.GetValue<CombatEndReason>("EndReason").ToString(), result.GetValue<CombatTeam>("WinnerTeam").ToString(),
        result.GetValue<int>("TotalTicks"), ReadOnly((result.Get<List<CombatantResult>>("Combatants") ?? new())
            .OrderBy(c => c.NpcId).Select(c => new CombatantResultSnapshot(c.NpcId, c.Team.ToString(), c.FinalStatus.ToString()))));

}
