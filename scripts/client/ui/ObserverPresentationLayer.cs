using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Domain.Combat;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

/// <summary>只用显示时钟和事实值绘制瞬态。无 Tween 回调，取消后不会访问旧节点或回写状态。</summary>
public partial class ObserverPresentationLayer : Control
{
    private ObserverBattleLayout? _layout;
    private ObserverBackpackView? practicePack;
    private ObserverArtCatalog art = null!;
    private IReadOnlyList<PresentationCue> _cues = Array.Empty<PresentationCue>();
    private readonly Dictionary<(int Generation, long Sequence), int> _textLanes = new();

    internal void Configure(ObserverBattleLayout layout)
    {
        _layout = layout;
        art = layout.Art;
    }

    // 单人闭关沿用真实分配、发动、消散事件，不创建敌方、拼点槽或交手镜头。
    internal void ConfigurePractice(ObserverBackpackView pack, ObserverArtCatalog catalog)
    {
        practicePack = pack;
        art = catalog;
    }

    public void Submit(IReadOnlyList<PresentationCue> cues)
    {
        _cues = cues;
        AssignTextLanes(cues);
        if (practicePack != null)
        {
            SubmitPack(practicePack, cues, null, false);
            QueueRedraw();
            return;
        }
        for (int i = 0; i < _layout!.Packs.Length; i++)
            SubmitPack(_layout.Packs[i], cues, _layout.Pending.Card(i), true);
        QueueRedraw();
    }

    private static void SubmitPack(ObserverBackpackView pack, IReadOnlyList<PresentationCue> cues,
        PendingSnapshot? pending, bool fliesIn)
    {
        var owned = cues.Where(c => c.Event.NpcId == pack.NpcId);
        var flashes = owned.Where(c => c.Event.CardUsed != null && c.Event.Card != null)
            .Select(c => new KeyValuePair<int, float>(c.Event.Card!.Id, MathF.Sin(c.Progress * MathF.PI)));
        var hidden = owned.Where(c => fliesIn && c.Event.CardAdded != null && c.Event.Card != null).Select(c => c.Event.Card!.Id);
        if (pending != null) hidden = hidden.Append(pending.CardId);
        pack.SetEffects(flashes, hidden);
        pack.SetRemovals(cues);
    }

    public override void _Draw()
    {
        if (practicePack != null)
        {
            foreach (var cue in _cues)
                if (cue.Event.ManaAssigned != null) DrawMana(cue, 1f);
            foreach (var cue in _cues)
                if (cue.Event.CultivationGain > 0) DrawCultivationGain(practicePack, cue);
            return;
        }
        if (_layout == null) return;
        float backpackOpacity = _layout.Stage.BackpackOpacity;
        if (backpackOpacity > .01f)
        {
            foreach (var cue in _cues)
            {
                if (cue.Event.ManaAssigned != null) DrawMana(cue, backpackOpacity);
                if (cue.Event.CardAdded != null) DrawAddedCard(cue, backpackOpacity);
            }
            for (int side = 0; side < _layout.Packs.Length; side++)
            {
                if (_layout.Pending.Flight(side) is { } flight && _layout.Pending.Card(side) is { } prepared)
                    DrawPreparedFlight(side, flight, prepared, backpackOpacity);
            }
        }
        // 同一击产生入包卡片时，结算数值始终在飞入的卡片上方。
        foreach (var cue in _cues)
            if (cue.Event.Applied != null) DrawApplied(cue);
        foreach (var cue in _cues)
            if (cue.Event.Damage != null) DrawDamage(cue);
    }

    private void DrawPreparedFlight(int side, PresentationCue cue, PendingSnapshot prepared, float opacity)
    {
        var layout = _layout!;
        var pack = layout.Packs[side];
        var stage = layout.Stage;
        var toLayer = GetGlobalTransform().AffineInverse();
        if (cue.Event.Card is not { Cells.Count: > 0, Center: { } pivot } source) return;
        var packToLayer = toLayer * pack.GetGlobalTransform();
        var from = packToLayer * pack.CardBounds(source.Cells.Select(cell => new CellSnapshot(cell.X, cell.Y)).ToArray());
        var origin = packToLayer * pack.CellCenter(pivot.X, pivot.Y);
        var to = (toLayer * stage.GetGlobalTransform()) * stage.ReadyCardBounds(side);
        float progress = Ease(cue.Progress);
        var center = origin.Lerp(to.GetCenter(), progress);
        center.Y -= MathF.Sin(progress * Mathf.Pi) * Math.Min(72, origin.DistanceTo(to.GetCenter()) * .21f);
        var size = from.Size.Lerp(to.Size, progress);
        stage.DrawPreparedCard(this, prepared, new Rect2(center - size / 2, size), opacity);
    }

    private void DrawMana(PresentationCue cue, float opacity)
    {
        var fact = cue.Event;
        var mana = fact.ManaAssigned!;
        var pack = Pack(fact.NpcId);
        if (pack == null || fact.Card is not { Cells.Count: > 0, Center: { } pivot } card) return;
        float p = (float)cue.Progress;
        var start = From(pack, pack.CellCenter(mana.SourceCell.X, mana.SourceCell.Y));
        var end = From(pack, pack.CellCenter(pivot.X, pivot.Y));
        float t = Ease(Mathf.Clamp((p - 0.12f) / 0.78f, 0, 1));
        var at = start.Lerp(end, t) + new Vector2(0, -MathF.Sin(t * MathF.PI) * Math.Min(36, start.DistanceTo(end) * 0.2f));
        var color = art.ManaColor(mana.Element);
        DrawCircle(start, 12 + p * 12, new Color(color, Math.Max(0, 1 - p * 4) * 0.65f * opacity));
        DrawCircle(at, 18, new Color(color, 0.16f * opacity));
        DrawLine(at, at.Lerp(start, 0.14f), new Color(color, 0.45f * opacity), 4);
        var texture = art.Mana(mana.Element);
        float size = p < 0.88f ? 30 : Mathf.Lerp(30, 14, (p - 0.88f) / 0.12f);
        if (texture != null) DrawTextureRect(texture, new Rect2(at - Vector2.One * size / 2, Vector2.One * size), false, new Color(Colors.White, opacity));
        else DrawCircle(at, size / 3, new Color(color, opacity));
        if (p > 0.8f) DrawArc(end, 12 + (p - 0.8f) * 70, 0, Mathf.Tau, 24, new Color(color, (1 - p) * 4 * opacity), 2);
    }

    private void DrawCultivationGain(ObserverBackpackView pack, PresentationCue cue)
    {
        var fact = cue.Event;
        if (pack.NpcId != fact.NpcId || fact.Card is not { Cells.Count: > 0, Center: { } pivot } card) return;

        // 取发动时的中心。卡牌随后滑动、被召回，飘字仍从原位升起。
        var at = From(pack, pack.CellCenter(pivot.X, pivot.Y));
        float p = cue.Progress;
        int lane = _textLanes[(cue.Generation, fact.Sequence)];
        float size = Mathf.Clamp(pack.Grid.Width * .32f, 21, 28);
        float pop = p < .20f ? MathF.Sin(p / .20f * MathF.PI) : 0;
        at.Y -= size * (.35f + 1.4f * p + 1.5f * lane);
        FloatingText($"修为+{fact.CultivationGain}", at, Mathf.RoundToInt(size * (1 + .16f * pop)),
            UiPalette.Get("text.gold"), Fade(p), 5);
    }

    private void DrawAddedCard(PresentationCue cue, float opacity)
    {
        var fact = cue.Event;
        var pack = Pack(fact.NpcId);
        int side = _layout!.Stage.IndexOf(fact.NpcId);
        if (pack == null || cue.AddedCard is not { Center: { } pivot } card || side < 0) return;
        var packToLayer = GetGlobalTransform().AffineInverse() * pack.GetGlobalTransform();
        var targetBounds = packToLayer * pack.CardBounds(card.Cells);
        var targetCenter = packToLayer * pack.CellCenter(pivot.X, pivot.Y);
        var stage = _layout!.Stage;
        // 入包反馈从靠近储物阵的下方离开，命中数字留在人身边。
        float lane = ((int)(fact.Sequence % 3) - 1) * 31;
        bool fromStage = stage.IsFighting;
        var start = fromStage
            ? From(stage, stage.FootAt(side) + new Vector2(-stage.Facing(side) * 54 + lane, 20))
            : From(stage, stage.HeadAt(side)) + new Vector2(lane, 68);
        float p = (float)cue.Progress;
        float travel = Ease(Mathf.Clamp((p - 0.23f) / 0.65f, 0, 1));
        var center = start.Lerp(targetCenter, travel) + new Vector2(0, -MathF.Sin(travel * MathF.PI) * (fromStage ? 10 : 55));
        float scale = Mathf.Lerp(fromStage ? .69f : 1.45f, 1, travel);
        float alpha = Mathf.Clamp(p / 0.12f, 0, 1) * opacity;
        var bounds = new Rect2(center + (targetBounds.Position - targetCenter) * scale, targetBounds.Size * scale);
        // 入包时也换算实际格子的大小；设计者缩放整块背包后，飞行卡与最终卡面连续衔接。
        var cells = pack.CardCells(card.Cells).Select(c => packToLayer * c)
            .Select(c => new Rect2(center + (c.Position - targetCenter) * scale, c.Size * scale)).ToArray();
        // 入包飞行不是一次成功释放；金色脉冲只来自 Submit 中该角色该实例的 CardUsed。
        ObserverCardPainter.Draw(this, _layout.Art, card, bounds, cells, pack.Grid.MainRow, alpha);
    }

    private void DrawDamage(PresentationCue cue)
    {
        var damage = cue.Event.Damage!;
        if (damage.HpDamage <= 0 && damage.ShieldAbsorbed <= 0) return;
        var stage = _layout!.Stage;
        int side = stage.IndexOf(damage.TargetNpcId);
        if (side < 0) return;
        float p = (float)cue.Progress;
        bool direct = BattlePresentationPlayer.IsDirectStrike(cue.Event);
        if (direct && p < BattlePresentationPlayer.StrikeContact) return;
        if (direct) p = (p - BattlePresentationPlayer.StrikeContact) / (1 - BattlePresentationPlayer.StrikeContact);
        if (!direct && stage.HoldsDamage(cue.Event)) p = .027f;
        bool heavy = ObserverDuelStage.HeavyHit(damage);
        float pop = p < .18f ? 1 + MathF.Sin(p / .18f * MathF.PI) * (heavy ? .42f : .29f) : 1;
        int lane = _textLanes.GetValueOrDefault((cue.Generation, cue.Event.Sequence));
        float fade = direct ? Math.Max(.83f * (1 - p), Fade(p)) : Fade(p);
        float spread = -stage.Facing(side) * (stage.IsFocused(side) ? stage.HeightAt(side) * .43f + 18 * p : 32);
        // 拼点牌在角色肩线上方。伤害字从外侧胸口往上飘，避开脸和卡面。
        float baseline = stage.IsFocused(side) ? stage.HeightAt(side) * .42f : 16;
        var at = stage.HeadAt(side) + new Vector2(lane % 2 == 0 ? spread : -spread, baseline + (lane / 2) * 54 - p * 27);
        if (damage.HpDamage > 0)
            StageText($"−{damage.HpDamage}", at, (int)((heavy ? 46 : 37) * pop), heavy ? UiPalette.Get("battle.heavy") : UiPalette.Get("battle.damage"), fade, heavy ? 8 : 6);
        if (damage.ShieldAbsorbed > 0)
        {
            float y = damage.HpDamage > 0 ? 23 : 0;
            StageText($"护盾 −{damage.ShieldAbsorbed}", at + new Vector2(0, y), 21, UiPalette.Get("battle.shield"), fade, 4);
        }
    }

    private void StageText(string text, Vector2 at, int size, Color color, float alpha, int outline)
    {
        var stage = _layout!.Stage;
        var limits = stage.TextLimits;
        float width = GetThemeDefaultFont().GetStringSize(text, fontSize: size).X;
        float maxWidth = (limits.Y - limits.X) * .46f;
        if (width > maxWidth)
        {
            size = Math.Max(12, (int)(size * maxWidth / width));
            width = GetThemeDefaultFont().GetStringSize(text, fontSize: size).X;
        }
        float margin = Math.Min(width / 2 + outline, (limits.Y - limits.X) / 2);
        at.X = Mathf.Clamp(at.X, limits.X + margin, limits.Y - margin);
        FloatingText(text, From(stage, at), size, color, alpha, outline);
    }

    private void DrawApplied(PresentationCue cue)
    {
        if (cue.Event.Card == null) return;
        var stage = _layout!.Stage;
        int side = stage.IndexOf(cue.Event.NpcId);
        if (side < 0) return;
        float p = (float)cue.Progress;
        int lane = _textLanes.GetValueOrDefault((cue.Generation, cue.Event.Sequence));
        float textY = stage.IsFocused(side) ? -28 : -18;
        if (_layout!.Art.CastElement(cue.Event) is { } element)
        {
            if (p < ObserverDuelStage.CastRelease) return;
            p = (p - ObserverDuelStage.CastRelease) / (1 - ObserverDuelStage.CastRelease);
            var actual = stage.HeadAt(side) + new Vector2(0, textY - lane * 24 - p * 11);
            StageText(ObserverArtCatalog.CardName(cue.Event.Card.Name, cue.Event.Card.DefineId) + " · 生效",
                actual, 21, ObserverArtCatalog.ElementColor(element).Lerp(Colors.White, .43f), Fade(p), 3);
            return;
        }
        var at = stage.HeadAt(side) + new Vector2(0, textY - lane * 24 - p * 10);
        StageText(ObserverArtCatalog.CardName(cue.Event.Card.Name, cue.Event.Card.DefineId) + " · 生效",
            at, 21, UiPalette.Get("text.gold"), Fade(p), 3);
    }

    private void FloatingText(string text, Vector2 at, int size, Color color, float alpha, int outline)
    {
        var font = GetThemeDefaultFont();
        float width = font.GetStringSize(text, fontSize: size).X;
        var pos = at - new Vector2(width / 2, 0);
        DrawStringOutline(font, pos, text, HorizontalAlignment.Left, -1, size, outline, new Color(UiPalette.Get("text.primary"), alpha));
        DrawString(font, pos, text, HorizontalAlignment.Left, -1, size, new Color(color, alpha));
    }

    /// <summary>战斗按人物、修炼按卡牌错开同时出现的文字。存活期间固定槽位，避免旧提示淡出时跳动。</summary>
    private void AssignTextLanes(IReadOnlyList<PresentationCue> cues)
    {
        var text = cues.Where(c => practicePack != null ? c.Event.CultivationGain > 0
            : c.Event.Applied != null || c.Event.Damage != null).ToArray();
        var alive = text.Select(c => (c.Generation, c.Event.Sequence)).ToHashSet();
        foreach (var key in _textLanes.Keys.Where(k => !alive.Contains(k)).ToArray()) _textLanes.Remove(key);
        foreach (var group in text.GroupBy(c => (Npc: c.Event.Damage?.TargetNpcId ?? c.Event.NpcId,
            Damage: c.Event.Damage != null, Card: practicePack == null ? null : c.Event.Card?.Id)))
        {
            var used = group.Where(c => _textLanes.ContainsKey((c.Generation, c.Event.Sequence)))
                .Select(c => _textLanes[(c.Generation, c.Event.Sequence)]).ToHashSet();
            foreach (var cue in group)
            {
                var key = (cue.Generation, cue.Event.Sequence);
                if (_textLanes.ContainsKey(key)) continue;
                int lane = 0;
                while (used.Contains(lane)) lane++;
                _textLanes[key] = lane; used.Add(lane);
            }
        }
    }

    private ObserverBackpackView? Pack(int npcId) => practicePack ?? _layout?.Packs.FirstOrDefault(p => p.NpcId == npcId);
    // 所有落点从控件转换到统一效果画布；窗口缩放不改变零基格坐标。
    private Vector2 From(CanvasItem control, Vector2 local) => GetGlobalTransform().AffineInverse() * (control.GetGlobalTransform() * local);
    private static float Ease(float p) => p * p * (3 - 2 * p);
    private static float Fade(float p) => Mathf.Clamp(p / 0.06f, 0, 1) * Mathf.Clamp((1 - p) / 0.27f, 0, 1);
}
