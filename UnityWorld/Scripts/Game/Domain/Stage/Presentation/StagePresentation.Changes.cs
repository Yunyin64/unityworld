#nullable enable
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain;

// 只在观察通道保存展示所需的前值。业务操作不需要知道镜头、显示进度或计时。
public abstract partial class Stage
{
    private long buffSequence;
    private Dictionary<long, StageBuffValue>? observedBuffs;
    private Dictionary<(int Npc, string Field), int?>? observedLimits;
    private Dictionary<(int Npc, int Equipment), StageEquipmentValue?>? observedEquipment;

    internal void RecordStatus(StageNpc npc, CombatantStatus before, CombatantStatus after)
    {
        if (PresentationRecordingEnabled && before != after)
            RecordChange(npc, new StageStatusChange(npc.Id, before, after));
    }

    // 零加值没有贡献，但覆盖或限制到零仍是有效操作。
    private static bool HasContribution(ModifierType type, float value) =>
        value != 0 || type is ModifierType.Override or ModifierType.ClampMin or ModifierType.ClampMax;

    internal void MarkCardModifier(CardModifier modifier)
    {
        if (currentEffect != null && modifier.StatModifiers?.Any(s => HasContribution(s.Type, s.Value)) == true)
            MarkPresentationEffect();
    }

    internal void RecordStatAdded(StageNpc npc, StatModifier modifier) =>
        RecordLimits(npc, HasContribution(modifier.Type, modifier.Value));

    // 只有实际施加或撤销修正才标记生效。开场、光环刷新等单纯读取上限的操作不标记。
    internal void RecordLimits(StageNpc npc, bool applied = false)
    {
        if (!PresentationRecordingEnabled) return;
        foreach (string field in LimitFields)
        {
            float value = npc.Stats.GetReadOnly(field, float.NaN);
            RecordLimit(npc, field, float.IsFinite(value) ? (int)value : null);
        }
        if (applied) MarkPresentationEffect();
    }

    private static readonly string[] LimitFields = ["HpMax", "MpMax", "SpMax"];

    internal void RecordLimit(StageNpc npc, string field, int? value)
    {
        if (!PresentationRecordingEnabled) return;
        var limits = observedLimits ??= new();
        var key = (npc.Id, field);
        if (limits.TryGetValue(key, out var previous)) RecordChange(npc, field, previous, value);
        limits[key] = value;
    }

    internal void RecordEquipment(StageNpc npc, bool applied = false)
    {
        if (!PresentationRecordingEnabled) return;
        var values = observedEquipment ??= new();
        foreach (var id in npc.EquipmentIds)
        {
            var key = (npc.Id, id);
            var after = npc.ReadPresentationEquipment(id);
            if (values.TryGetValue(key, out var before) && before != after)
                RecordChange(npc, new StageEquipmentChange(npc.Id, id, before, after));
            values[key] = after;
        }
        if (applied) MarkPresentationEffect();
    }

    internal void ObserveBuff(StageNpcModifier buff)
    {
        // 即使关闭事件流，单独查看快照时也使用相同的实例编号。
        buff.ObservationId = ++buffSequence;
        if (buff.Duration > 0) buff.Ticks.Changed = () => RecordBuff(buff);
        RecordBuff(buff);
    }

    internal void RecordBuff(StageNpcModifier buff, bool removed = false)
    {
        if (!PresentationRecordingEnabled || buff.ObservationId == 0) return;
        var values = observedBuffs ??= new();
        var before = values.GetValueOrDefault(buff.ObservationId);
        var after = removed || buff.IsExpired() ? null : StageBuffValue.From(buff);
        if (before == after) return;
        if (after == null) values.Remove(buff.ObservationId);
        else values[buff.ObservationId] = after;
        RecordChange(buff.Owner, new StageBuffChange(buff.Owner.Id, before, after));
    }

    internal void RecordRoundChange(StageNpc owner)
    {
        if (!PresentationRecordingEnabled) return;
        foreach (var buff in owner.GetAllModifiers())
            if (buff.RemainingRounds.HasValue) RecordBuff(buff);
    }

    // 只读合并卡上修正，不执行动态属性钩子。候补重新部署时直接取入场值。
    internal IDisposable? ObserveAmmoCapacity(StageCard card)
    {
        if (!PresentationRecordingEnabled || !card.IsAmount || !card.Owner.Backpack.Placements.ContainsKey(card.Id))
            return null;
        var before = card.ReadAmmoCapacity();
        return new ScopeExit(() => RecordCardChange(card, "AmmoCapacity", before, card.ReadAmmoCapacity()));
    }

    internal void RecordCardChange<T>(StageCard card, string field, T before, T after)
    {
        if (!PresentationRecordingEnabled || !card.Owner.Backpack.Placements.ContainsKey(card.Id) ||
            EqualityComparer<T>.Default.Equals(before, after)) return;
        RecordChange(card.Owner, new StageCardChange<T>(card.Owner.Id, card.Id, field, before, after));
    }

    // 仅用于已确认生效的操作。候补卡没有盘面变化，也要标记施加效果的来源卡。
    internal void RecordCardEffect<T>(StageCard card, string field, T before, T after)
    {
        RecordCardChange(card, field, before, after);
        MarkPresentationEffect();
    }

    internal void RecordManaCell(StageBackpack pack, BackpackCell cell, ElementType element, bool removed = false)
    {
        if (!PresentationRecordingEnabled) return;
        var at = new PresentationCell(cell.X, cell.Y);
        if (removed)
            RecordPresentation(StagePresentationKind.ManaRemoved, pack.Owner,
                removed: new(at, element.ToString(), pack.CardAt(cell).HasValue));
        else
            RecordChange(pack.Owner, new StageCellChange(pack.Owner.Id, at, element.ToString()));
        MarkPresentationEffect();
    }

    internal void RecordManaDraw(StageNpc npc, int paid) =>
        RecordPresentation(StagePresentationKind.ManaDrawPaid, npc, manaDrawMp: paid);

    internal void RecordCultivation(int amount, StageCard? source)
    {
        var card = MarkPresentationEffect() ?? source;
        if (card != null) RecordPresentation(StagePresentationKind.CultivationGained, card.Owner, card, cultivationGain: amount);
    }

    internal IReadOnlyList<string>? CaptureCharge(IReadOnlyList<ElementType> elements) =>
        PresentationRecordingEnabled ? PresentationCopy(elements.Select(e => e.ToString())) : null;

    // 充入只追加一枚，可由终值还原前值。剥离可能删掉多枚，沿用操作前保存的顺序。
    internal void RecordCharge(StageCard card, BackpackCell? source = null, IReadOnlyList<string>? before = null)
    {
        if (!PresentationRecordingEnabled) return;
        var snapshot = source.HasValue ? PresentationCard(card) : null;
        var after = snapshot?.AssignedElements ?? CaptureCharge(card.AssignedElements)!;
        before ??= PresentationCopy(after.SkipLast(1));
        if (source is { } cell)
            RecordPresentation(StagePresentationKind.ManaAssigned, card.Owner, cardSnapshot: snapshot,
                mana: new(new(cell.X, cell.Y), after[^1], before, after, card.Owner.Backpack.ManaDustEnabled));
        else
            RecordCardChange(card, nameof(card.AssignedElements), before, after);
    }

    internal void RecordSlide(StageCard card, BackpackPosition from, BackpackPosition to, IReadOnlyList<BackpackCell> oldCells)
    {
        if (!PresentationRecordingEnabled) return;
        var pack = card.Owner.Backpack;
        var rotation = pack.GetCardRotation(card.Id)!.Value;
        StageCardPosition At(BackpackPosition position, IReadOnlyList<BackpackCell> cells) =>
            new(new(position.X - 1, position.Y - 1), rotation, PresentationCopy(cells.Select(c => new PresentationCell(c.X, c.Y))));
        RecordCardEffect(card, "Position", At(from, oldCells), At(to, pack.GetCardCells(card.Id)));
    }

    // 入队时只标记来源卡。实际落格由 RecordEntry 记录，不替玩法选择位置。
    internal void MarkCardAddition(StageBackpack pack, StageCard card)
    {
        if (PresentationRecordingEnabled && currentEffect != null && card != null && !pack.Placements.ContainsKey(card.Id) &&
            pack.FindPlacement(card, card.IsWound) != null) MarkPresentationEffect();
    }

    internal (StagePresentationCard? Card, int Sp) CaptureField(StageNpc npc, StageCard? leaving = null) =>
        PresentationRecordingEnabled ? (leaving == null ? null : PresentationCard(leaving), npc.GetSp()) : default;

    // Start 内部的阶段切换和被动效果属于子操作。退出后，入场和伤口通知仍指向落格本身。
    internal IDisposable? RecordEntry(StageCard card, int before, IReadOnlyList<KeyValuePair<BackpackCell, ElementType>> replaced)
    {
        if (!PresentationRecordingEnabled) return null;
        var owner = card.Owner;
        RecordPresentation(StagePresentationKind.CardAddedToBackpack, owner, card,
            added: new CardAddedPresentation(PresentationCopy(replaced.Select(p =>
                new PresentationManaCell(new(p.Key.X, p.Key.Y), p.Value.ToString())))),
            change: Occupancy(owner, before));
        return EnterPresentationOrigin(presentationOrigin);
    }

    internal void RecordExit(StageNpc owner, (StagePresentationCard? Card, int Sp) before, bool recall)
    {
        if (before.Card == null) return;
        RecordPresentation(recall ? StagePresentationKind.CardRecalledFromBackpack : StagePresentationKind.CardRemovedFromBackpack,
            owner, cardSnapshot: before.Card, change: Occupancy(owner, before.Sp));
    }

    private static StageValueChange? Occupancy(StageNpc owner, int before)
    {
        int after = owner.GetSp();
        return before == after ? null : new StageValueChange(owner.Id, "Sp", before, after);
    }

    internal void RecordDamage(StageNpc target, DamageInfo info, int hpBefore, int shieldBefore)
    {
        if (!PresentationRecordingEnabled) return;
        var source = info.SourceCard == null ? null : PresentationCard(info.SourceCard);
        int hp = target.GetHp(), shield = target.ShieldValue;
        RecordPresentation(StagePresentationKind.DamageResolved, target, cardSnapshot: source,
            damage: new DamagePresentation(info.SourceNpc?.Id, source, target.Id, hpBefore, hp,
                Math.Max(0, hpBefore - hp), shieldBefore - shield, info.damageType.ToString(), info.ElementType.ToString()),
            change: shield == shieldBefore ? null : new StageValueChange(target.Id, "Shield", shieldBefore, shield));
    }

    internal void RecordChange(StageNpc npc, string field, int? before, int? after)
    {
        if (PresentationRecordingEnabled && before != after)
            RecordChange(npc, new StageValueChange(npc.Id, field, before, after));
    }

    private void RecordChange(StageNpc npc, StageStateChange change) =>
        RecordPresentation(StagePresentationKind.StateChanged, npc, change: change);
}
