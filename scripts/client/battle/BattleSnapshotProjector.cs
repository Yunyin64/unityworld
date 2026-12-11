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
    public void CaptureInitial(CombatScene scene)
    {
        foreach (var npc in scene.GetCombatants().Values)
        {
            var cache = npc.Stats.GetFinalCache();
            _initialReferences[npc.Id] = (Existing(cache, "HpMax"), Existing(cache, "MpMax"), Existing(cache, "SpMax"),
                BattleActorLook.FromData(npc.Owner.AppearanceData));
        }
    }
    public NpcSnapshot CopyNpc(CombatNpc npc)
    {
        var pack = npc.Backpack;
        var valid = new List<CellSnapshot>();
        var dust = new List<CellSnapshot>();
        var equipment = new List<CellSnapshot>();
        var expansion = new List<CellSnapshot>();
        for (var y = 0; y < pack.Height; y++)
        for (var x = 0; x < pack.Width; x++)
        {
            var cell = new BackpackCell(x, y);
            if (!pack.TryGetCell(cell, out var tile)) continue;
            var position = new CellSnapshot(x, y);
            valid.Add(position);
            if (tile.IsEquipCell) equipment.Add(position);
            if (tile.IsExpansionCell) expansion.Add(position);
            if (pack.HasManaDust(cell)) dust.Add(position);
        }
        var backpack = new BackpackSnapshot(pack.Width, pack.Height, pack.Capacity, pack.MainCardId,
            pack.Row, pack.Round, pack.ScanProgress, pack.HasteTicks, pack.SlowTicks, valid.AsReadOnly(),
            ReadOnly(pack.Mana.Where(p => !p.Value.Equals(ElementType.Dust)).OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X)
                .Select(p => new ManaSnapshot(p.Key.X, p.Key.Y, p.Value.ToString()))))
        {
            ManaDust = dust.AsReadOnly(),
            EquipmentCells = equipment.Count == 0 ? null : equipment.AsReadOnly(),
            ExpansionCells = expansion.Count == 0 ? null : expansion.AsReadOnly()
        };
        var cards = ReadOnly(npc.GetField().OrderBy(c => c.Id).Select(card =>
        {
            if (!pack.Placements.ContainsKey(card.Id))
                throw new InvalidOperationException($"战斗卡实例 {card.Id}:{card.DefineId} 缺少背包布局，观察器不能补造位置。");
            // 坐标始终取自本场背包，不从世界卡或卡属性中推导位置。
            var cells = ReadOnly(pack.GetCardCells(card.Id).Select(c => new CellSnapshot(c.X, c.Y)));
            var phase = card.Phase.ToString();
            var equip = card.GetEquip();
            return new CardSnapshot(card.Id, card.DefineId, card.DisplayName, card.BaseData.Size, phase,
                card.IsFrozen, card.UseCount, card.ApplyCount, card.IsMainCard(),
                card.IsWound, cells, ReadOnly(card.AssignedElements.Select(e => e.ToString())),
                ReadOnly(card.BaseData.ManaCost.OrderBy(p => p.Key.ToString(), StringComparer.Ordinal)
                    .Select(p => new ElementAmount(p.Key.ToString(), p.Value))))
            {
                Rotation = (int)(pack.GetCardRotation(card.Id) ?? BackpackRotation.None),
                IsEquipped = pack.IsEquipped(card.Id),
                IsVital = card.IsVitalCard(),
                Keywords = ReadOnly(card.GetKeywords()),
                AmmoRemaining = card.CurrentAmount >= 0 ? card.CurrentAmount : null,
                AmmoCapacity = card.ReadAmmoCapacity(),
                Equipment = equip == null ? null : new EquipmentSnapshot(equip.Attack, equip.Defend, equip.Speed),
                GongFaPoints = card.IsGongFaCard ? GongFaMgr.Instance?.GetById(card.Id)?.CurrentPoint : null
            };
        }));
        var buffs = ReadOnly(npc.GetAllModifiers().OrderBy(m => m.Id, StringComparer.Ordinal)
            .Select(m => new BuffSnapshot(m.Id, m.DefineId, m.DisplayName ?? m.DefineId, m.CurrentStack,
                m.Duration, m.RemainingTime, m.ExpirePolicy.ToString())
            {
                RemainingRounds = m.RemainingRounds
            }));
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

    private static int ReadMax(CombatNpc npc, string key)
    {
        var value = npc.Stats.GetReadOnly(key, float.NaN);
        if (!float.IsFinite(value)) throw new InvalidOperationException($"{key} 上限不可用。");
        return checked((int)value);
    }

    private static float? Existing(Dictionary<string, object> cache, string key) =>
        cache.TryGetValue(key, out var value) && value is float number && float.IsFinite(number) ? number : null;
    private static IReadOnlyList<T> ReadOnly<T>(IEnumerable<T> values) => Array.AsReadOnly(values.ToArray());
    public static BattleResultSnapshot CopyResult(CombatResult result) => new(
        result.GetValue<CombatEndReason>("EndReason").ToString(), result.GetValue<CombatTeam>("WinnerTeam").ToString(),
        result.GetValue<int>("TotalTicks"), ReadOnly((result.Get<List<CombatantResult>>("Combatants") ?? new())
            .OrderBy(c => c.NpcId).Select(c => new CombatantResultSnapshot(c.NpcId, c.Team.ToString(), c.FinalStatus.ToString()))));

}
