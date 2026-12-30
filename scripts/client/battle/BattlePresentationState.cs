using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace Xianxia.Client.Battle;

/// <summary>只归并已记录的值；不推导玩法。作用于副本，绝不修改核心。</summary>
internal static class BattlePresentationState
{
    // 只有扫描时钟跟着已提交的 Tick 走。其他显示值从上一帧继承，只由已经播到的事实修改。
    internal static BattleSnapshot AdvanceClock(BattleSnapshot display, BattleSnapshot latest)
    {
        if (display.Tick == latest.Tick) return display;
        return latest with
        {
            CurrentTargetId = display.CurrentTargetId, IsFinished = false, Result = null,
            Participants = Array.AsReadOnly(display.Participants.Select(npc =>
            {
                var clock = latest.Participants.Single(n => n.Id == npc.Id).Backpack;
                return npc with { Backpack = clock with { Mana = npc.Backpack.Mana, ManaDust = npc.Backpack.ManaDust } };
            }).ToArray())
        };
    }

    // 起飞只处理源格，抵达才充入卡牌。旧飞行从此不会再碰源格。
    internal static BattleSnapshot Begin(BattleSnapshot snapshot, StagePresentationEvent fact) =>
        fact.ManaAssigned is { } transfer
            ? Change(snapshot, fact.NpcId, n => SetCell(n, transfer.SourceCell, transfer.LeavesDust ? "Dust" : null))
            : snapshot;

    internal static BattleSnapshot Apply(BattleSnapshot snapshot, StagePresentationEvent fact)
    {
        if (fact.Damage is { } damage)
            snapshot = Change(snapshot, damage.TargetNpcId, npc => npc with { Hp = damage.HpAfter });
        if (fact.ManaRemoved is { } removed)
            snapshot = Change(snapshot, fact.NpcId, n => SetCell(n, removed.Cell, null));
        if (fact.Card is { } card)
        {
            if (fact.ManaAssigned is { } mana)
                snapshot = Change(snapshot, fact.NpcId, n => Card(n, card.Id, c => c with { AssignedElements = mana.After }));
            if (fact.CardUsed is { } used)
                snapshot = Change(snapshot, fact.NpcId, n => Card(n, card.Id, c => c with
                {
                    AssignedElements = used.After, UseCount = card.UseCount
                }));
            if (fact.Pending is { } pending)
                snapshot = Change(snapshot, fact.NpcId, n => n with { Pending = pending.Entered
                    ? new PendingSnapshot(card.Id, card.DefineId, card.Name, pending.ContestType, pending.Value, pending.Element) : null });
            if (fact.CardAdded != null)
                snapshot = Change(snapshot, fact.NpcId, n => n with
                {
                    Cards = Array.AsReadOnly(n.Cards.Append(Copy(card, n.Backpack.MainCardId)).OrderBy(c => c.Id).ToArray())
                });
            if (fact.LeavesBackpack)
                snapshot = Change(snapshot, fact.NpcId, n => n with
                {
                    Cards = Array.AsReadOnly(n.Cards.Where(c => c.Id != card.Id).ToArray())
                });
        }
        foreach (var change in fact.Changes)
        {
            if (change is StageValueChange { Field: "Target" } target)
            {
                if (target.NpcId == snapshot.MainPlayerId)
                    snapshot = snapshot with { CurrentTargetId = target.After };
                continue;
            }
            if (change is StageStatusChange { After: not CombatantStatus.Active } &&
                (change.NpcId == snapshot.MainPlayerId || change.NpcId == snapshot.CurrentTargetId))
                snapshot = snapshot with { CurrentTargetId = null };
            snapshot = Change(snapshot, change.NpcId, n => ApplyChange(n, change));
        }
        return snapshot;
    }

    private static NpcSnapshot ApplyChange(NpcSnapshot npc, StageStateChange change) => change switch
    {
        StageEquipmentChange equipment => npc with
        {
            Cards = Array.AsReadOnly(npc.Cards.Select(c => c.EquipmentId == equipment.EquipmentId
                ? c with { Equipment = equipment.After } : c).ToArray())
        },
        StageBuffChange buff => UpdateBuff(npc, buff),
        StageCellChange cell => SetCell(npc, cell.Cell, cell.Element),
        StageCardChange changeCard => Card(npc, changeCard.CardId, card => changeCard switch
        {
            StageCardChange<StageCardPhase> phase => card with { Phase = phase.After.ToString() },
            StageCardChange<bool> frozen => card with { IsFrozen = frozen.After },
            StageCardChange<int?> { Field: "CurrentAmount" } ammo => card with { AmmoRemaining = ammo.After },
            StageCardChange<int?> { Field: "AmmoCapacity" } capacity => card with { AmmoCapacity = capacity.After },
            StageCardChange<int?> { Field: "ApplyCount" } count => card with { ApplyCount = count.After!.Value },
            StageCardChange<int?> { Field: "Stack" } stack => card with { Stack = stack.After!.Value },
            StageCardChange<IReadOnlyList<string>> elements => card with { AssignedElements = elements.After },
            StageCardChange<StageCardPosition> move => card with
            {
                Center = new(move.After.Center.X, move.After.Center.Y), Rotation = (int)move.After.Rotation,
                Cells = Array.AsReadOnly(move.After.Cells.Select(c => new CellSnapshot(c.X, c.Y)).ToArray())
            },
            _ => throw new InvalidOperationException($"未识别的卡牌变化 {changeCard.Field}")
        }),
        StageStatusChange status => npc with { Status = status.After.ToString() },
        StageValueChange value => value.Field switch
        {
            "Hp" => npc with { Hp = value.After!.Value },
            "Mp" => npc with { Mp = value.After!.Value },
            "Sp" => npc with { Sp = value.After!.Value },
            "Shield" => npc with { Shield = value.After!.Value },
            "HpMax" => npc with { HpMax = value.After },
            "MpMax" => npc with { MpMax = value.After },
            "SpMax" => npc with { SpMax = value.After },
            _ => throw new InvalidOperationException($"未识别的角色变化 {value.Field}")
        },
        _ => throw new InvalidOperationException($"未识别的表现变化 {change}")
    };

    private static NpcSnapshot UpdateBuff(NpcSnapshot npc, StageBuffChange change)
    {
        long id = (change.After ?? change.Before!).ObservationId;
        var buffs = npc.Buffs.Where(b => b.ObservationId != id);
        if (change.After != null) buffs = buffs.Append(BattleSnapshotProjector.CopyBuff(change.After));
        return npc with { Buffs = Array.AsReadOnly(buffs.OrderBy(b => b.ObservationId).ToArray()) };
    }

    private static NpcSnapshot SetCell(NpcSnapshot npc, PresentationCell cell, string? element)
    {
        var pack = npc.Backpack;
        var mana = pack.Mana.Where(m => m.X != cell.X || m.Y != cell.Y);
        var dust = pack.ManaDust.Where(m => m.X != cell.X || m.Y != cell.Y);
        if (element == "Dust") dust = dust.Append(new(cell.X, cell.Y));
        else if (element != null) mana = mana.Append(new(cell.X, cell.Y, element));
        return npc with { Backpack = pack with
        {
            Mana = Array.AsReadOnly(mana.OrderBy(m => m.Y).ThenBy(m => m.X).ToArray()),
            ManaDust = Array.AsReadOnly(dust.OrderBy(m => m.Y).ThenBy(m => m.X).ToArray())
        } };
    }

    private static BattleSnapshot Change(BattleSnapshot snapshot, int id, Func<NpcSnapshot, NpcSnapshot> change) =>
        snapshot with { Participants = Array.AsReadOnly(snapshot.Participants.Select(n => n.Id == id ? change(n) : n).ToArray()) };
    private static NpcSnapshot Card(NpcSnapshot npc, int id, Func<CardSnapshot, CardSnapshot> change) =>
        npc with { Cards = Array.AsReadOnly(npc.Cards.Select(c => c.Id == id ? change(c) : c).ToArray()) };

    internal static CardSnapshot Copy(StagePresentationCard card, int mainId) => new(card.Id, card.DefineId, card.Name,
        card.Size, card.Phase.ToString(), card.IsFrozen, card.UseCount, card.ApplyCount, card.Id == mainId, card.Keywords.Contains("Wound"),
        Array.AsReadOnly(card.Cells.Select(c => new CellSnapshot(c.X, c.Y)).ToArray()), card.AssignedElements,
        Array.AsReadOnly(card.ManaCost.Select(m => new ElementAmount(m.Element, m.Count)).ToArray()))
        {
            Rotation = card.Cells.Count == 0 ? 0 : (int)card.Rotation!.Value,
            Center = card.Center is { } p ? new(p.X, p.Y) : null,
            Shape = Array.AsReadOnly(card.Shape.Select(c => new BackpackCell(c.X, c.Y)).ToArray()),
            EquipmentId = card.EquipmentId, Equipment = card.Equipment, IsVital = card.IsVital, IsEquipped = card.IsEquipped,
            Keywords = card.Keywords, AmmoRemaining = card.AmmoRemaining, AmmoCapacity = card.AmmoCapacity,
            Stack = card.Stack, GongFaPoints = card.GongFaPoints, GongFaStats = card.GongFaStats
        };
}
