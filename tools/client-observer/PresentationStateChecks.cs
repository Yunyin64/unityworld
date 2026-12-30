using System.Text.Json;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Battle;

/// <summary>独立消费 v3 事件。基线之后的快照只参与比较，不用它补写持有值。</summary>
internal sealed class PresentationStateChecks
{
    private BattleSnapshot state = BattleSnapshot.Empty;
    private string session = "";
    private int tick;
    private long sequence;
    private readonly BattlePresentationPlayer player = new();

    internal void Accept(BattlePresentationFrame frame)
    {
        if (frame.IsInitialization)
        {
            session = frame.SessionId;
            state = frame.Snapshot;
            tick = 0;
            sequence = frame.LastSequence;
        }
        else
        {
            tick++;
            Equal(0, "session", session, frame.SessionId);
            Equal(0, "tick", tick, frame.Tick);
            foreach (var fact in frame.Events)
            {
                sequence++;
                Equal(fact.NpcId, "sequence", sequence, fact.Sequence);
                Equal(fact.NpcId, "tick", tick, fact.Tick);
                if (fact.CauseSequence is long cause && (cause < 1 || cause >= sequence))
                    throw Difference(fact.NpcId, "cause", $"1..{sequence - 1}", cause);
                CheckBefore(fact);
                state = BattlePresentationState.Begin(state, fact);
                state = BattlePresentationState.Apply(state, fact);
            }
            Equal(0, "lastSequence", sequence, frame.LastSequence);
            Compare(frame.Snapshot, state);
        }
        player.Submit(frame);
        player.Update(.1);
        if (player.Diagnostic != null) throw Difference(0, "播放", "正常", player.Diagnostic);
        if (!frame.Snapshot.IsFinished) return;
        player.Update(10000);
        Compare(frame.Snapshot, player.DisplaySnapshot);
        Equal(0, "终局", frame.Snapshot.Result, player.DisplaySnapshot.Result);
    }

    private void CheckBefore(StagePresentationEvent fact)
    {
        var npc = state.Participants.Single(n => n.Id == fact.NpcId);
        var card = npc.Cards.FirstOrDefault(c => c.Id == fact.Card?.Id);
        if (fact.Damage is { } hit) Equal(npc.Id, "命中前 HP", hit.HpBefore, npc.Hp);
        if (fact.CardAdded != null) Equal(npc.Id, $"入包前 #{fact.Card!.Id}", null, card);
        if (fact.LeavesBackpack) Equal(npc.Id, $"离场前 #{fact.Card!.Id}", fact.Card.Id, card?.Id);
        if (fact.Pending is { } pending)
            Equal(npc.Id, "待发", pending.Entered ? null : fact.Card?.Id, npc.Pending?.CardId);
        string? Element(PresentationCell cell) =>
            npc.Backpack.ManaDust.Contains(new CellSnapshot(cell.X, cell.Y)) ? "Dust" :
            npc.Backpack.Mana.FirstOrDefault(m => m.X == cell.X && m.Y == cell.Y)?.Element;
        if (fact.ManaAssigned is { } transfer)
        {
            Equal(npc.Id, $"吸灵 #{card?.Id}", transfer.Before, card?.AssignedElements);
            Equal(npc.Id, transfer.SourceCell.ToString(), transfer.Element, Element(transfer.SourceCell));
        }
        if (fact.ManaRemoved is { } removed)
            Equal(npc.Id, removed.Cell.ToString(), removed.Element, Element(removed.Cell));
        if (fact.CardUsed is { } used)
        {
            Equal(npc.Id, $"使用 #{card?.Id}", used.Before, card?.AssignedElements);
            Equal(npc.Id, $"次数 #{card?.Id}", fact.Card!.UseCount - 1, card?.UseCount);
        }
        foreach (var change in fact.Changes)
        {
            Equal(npc.Id, "角色", npc.Id, change.NpcId);
            switch (change)
            {
                case StageValueChange value:
                    if (value.Field == "Target" && (state.MainPlayerId != npc.Id || state.CurrentTargetId == null)) break;
                    Equal(npc.Id, value.Field, value.Before, value.Field switch
                    {
                        "Hp" => npc.Hp, "Mp" => npc.Mp, "Sp" => npc.Sp, "Shield" => npc.Shield,
                        "HpMax" => npc.HpMax, "MpMax" => npc.MpMax, "SpMax" => npc.SpMax,
                        "Target" => state.CurrentTargetId,
                        _ => throw Difference(npc.Id, value.Field, "已知字段", value)
                    });
                    break;
                case StageStatusChange status:
                    Equal(npc.Id, "状态", status.Before.ToString(), npc.Status);
                    break;
                case StageCellChange cell:
                    Equal(npc.Id, cell.Cell.ToString(), null, Element(cell.Cell));
                    break;
                case StageBuffChange buff:
                    long id = (buff.After ?? buff.Before!).ObservationId;
                    Equal(npc.Id, $"Buff #{id}", buff.Before == null ? null : BattleSnapshotProjector.CopyBuff(buff.Before),
                        npc.Buffs.FirstOrDefault(b => b.ObservationId == id));
                    break;
                case StageEquipmentChange equip:
                    foreach (var bound in npc.Cards.Where(c => c.EquipmentId == equip.EquipmentId))
                        Equal(npc.Id, $"装备 #{bound.Id}", equip.Before, bound.Equipment);
                    break;
                case StageCardChange update:
                    var target = npc.Cards.FirstOrDefault(c => c.Id == update.CardId);
                    string field = $"卡 #{update.CardId} {update.Field}";
                    if (target == null) throw Difference(npc.Id, field, "在场", null);
                    switch (update)
                    {
                        case StageCardChange<StageCardPhase> phase: Equal(npc.Id, field, phase.Before.ToString(), target.Phase); break;
                        case StageCardChange<bool> freeze: Equal(npc.Id, field, freeze.Before, target.IsFrozen); break;
                        case StageCardChange<int?> count:
                            Equal(npc.Id, field, count.Before, update.Field switch
                            {
                                "ApplyCount" => target.ApplyCount, "Stack" => target.Stack,
                                "CurrentAmount" => target.AmmoRemaining, "AmmoCapacity" => target.AmmoCapacity,
                                _ => throw Difference(npc.Id, field, "已知字段", count)
                            });
                            break;
                        case StageCardChange<IReadOnlyList<string>> elements:
                            Equal(npc.Id, field, elements.Before, target.AssignedElements);
                            break;
                        case StageCardChange<StageCardPosition> move:
                            Equal(npc.Id, field, move.Before.Cells, target.Cells);
                            Equal(npc.Id, field, move.Before.Center, target.Center);
                            Equal(npc.Id, field, (int)move.Before.Rotation, target.Rotation);
                            break;
                    }
                    break;
            }
        }
    }

    private void Compare(BattleSnapshot expected, BattleSnapshot actual)
    {
        Equal(0, "目标", expected.CurrentTargetId, actual.CurrentTargetId);
        foreach (var npc in expected.Participants)
        {
            var value = actual.Participants.Single(n => n.Id == npc.Id);
            void Match(string field, object? before, object? after) => Equal(npc.Id, field, before, after);
            Match("HP", npc.Hp, value.Hp);
            Match("MP", npc.Mp, value.Mp);
            Match("SP", npc.Sp, value.Sp);
            Match("护盾", npc.Shield, value.Shield);
            Match("HpMax", npc.HpMax, value.HpMax);
            Match("MpMax", npc.MpMax, value.MpMax);
            Match("SpMax", npc.SpMax, value.SpMax);
            Match("状态", npc.Status, value.Status);
            Match("待发", npc.Pending, value.Pending);
            Match("Buff", npc.Buffs, value.Buffs);
            Match("格上灵元", npc.Backpack.Mana, value.Backpack.Mana);
            Match("灵尘", npc.Backpack.ManaDust, value.Backpack.ManaDust);
            Match("在场卡数", npc.Cards.Count, value.Cards.Count);
            foreach (var card in npc.Cards)
                Match($"卡 #{card.Id}", card, value.Cards.FirstOrDefault(c => c.Id == card.Id));
        }
    }

    private void Equal(int npc, string field, object? expected, object? actual)
    {
        if (!Equals(expected, actual) && JsonSerializer.Serialize(expected) != JsonSerializer.Serialize(actual))
            throw Difference(npc, field, expected, actual);
    }

    private InvalidOperationException Difference(int npc, string field, object? expected, object? actual) =>
        new($"STATE_DIFF session={session} tick={tick} sequence={sequence} npc={npc} field={field} " +
            $"expected={JsonSerializer.Serialize(expected)} actual={JsonSerializer.Serialize(actual)}");
}
