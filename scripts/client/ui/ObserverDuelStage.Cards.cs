using Godot;
using System;
using UnityWorld.Game.Domain.Combat;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

public partial class ObserverDuelStage
{
    internal Rect2 ReadyCardBounds(int side)
    {
        int index = _layout?.Packs[side].NpcId is int id ? IndexOf(id) : -1;
        return ReadyCardBounds(side, index);
    }

    private Rect2 ReadyCardBounds(int side, int index)
    {
        var actor = index >= 0 ? actors[index] : default;
        float height = Mathf.Clamp(GetViewportRect().Size.Y * .082f, 53, 88);
        float width = height * .73f;
        int outward = side == 0 ? -1 : 1;
        var center = actor.Foot + new Vector2(outward * (actor.Height * .78f + width * .55f + 13), -actor.Height * .70f);
        center.X = Mathf.Clamp(center.X, width / 2 + 12, Size.X - width / 2 - 12);
        center.Y = Mathf.Clamp(center.Y, height / 2 + 8, Size.Y - height / 2 - 10);
        return new Rect2(center - new Vector2(width, height) / 2, new Vector2(width, height));
    }

    private void DrawReadyCard(int side)
    {
        if (_layout!.Pending.Card(side) is not { } pending || _layout.Pending.Flight(side) != null) return;
        // 起镜时小牌沿人物外侧放大，已经打出的牌随镜头结束离场。
        var fact = _shot?.Event;
        var contest = fact?.Contest;
        var id = _layout.Packs[side].NpcId;
        var action = contest?.Left.NpcId == id ? contest?.Left : contest?.Right.NpcId == id ? contest?.Right : null;
        var source = action?.Card;
        if (fact?.Damage is { } impact && impact.SourceNpcId == id)
            source = impact.SourceCard ?? fact.Card;
        float opacity = BackpackOpacity * (source?.Id == pending.CardId ? 1 - ContestCardsOpacity : 1);
        if (opacity > .01f) DrawPreparedCard(this, pending, ReadyCardBounds(side), opacity);
    }

    internal void DrawPreparedCard(Control surface, PendingSnapshot pending, Rect2 bounds, float alpha)
    {
        var element = ObserverArtCatalog.ElementColor(pending.Element);
        if (bounds.Size.X < 10 || bounds.Size.Y < 10) return;
        var bronze = new Color("c78e51", alpha);
        var bright = new Color("ffda95", alpha);
        var font = surface.GetThemeDefaultFont();
        float width = bounds.Size.X - 6;
        surface.DrawRect(bounds.Grow(2), new Color("081519", alpha * .76f));
        surface.DrawRect(bounds, new Color("10292c", alpha * .98f));
        surface.DrawRect(bounds, bronze, false, 1.5f);
        // 同一张待发牌随飞行缩放。只有能容纳两行时才分出“待发·五行”栏，不借用释放光效。
        bool hasHeader = bounds.Size.Y >= 51 && width >= 31;
        int tagSize = Math.Clamp((int)(width / 3.5f), 10, 12);
        float headerHeight = hasHeader ? tagSize + 6 : 0;
        if (hasHeader)
        {
            string tag = "待发";
            string key = ObserverArtCatalog.ElementName(pending.Element);
            if (key.Length == 1 && font.GetStringSize($"待发·{key}", fontSize: tagSize).X <= width)
                tag += "·" + key;
            surface.DrawRect(new Rect2(bounds.Position + new Vector2(2, 2),
                new Vector2(bounds.Size.X - 4, headerHeight)), new Color("10453f", alpha));
            surface.DrawString(font, bounds.Position + new Vector2(3, headerHeight - 1), tag,
                HorizontalAlignment.Center, width, tagSize, new Color(element, alpha));
        }
        string name = ObserverArtCatalog.CardName(pending.Name, pending.DefineId);
        int size = Math.Clamp((int)(bounds.Size.Y * .18f), 10, 14);
        while (size > 10 && font.GetStringSize(name, fontSize: size).X > width) size--;
        if (font.GetStringSize(name, fontSize: size).X > width)
        {
            while (name.Length > 1 && font.GetStringSize(name + "…", fontSize: size).X > width) name = name[..^1];
            name += "…";
        }
        var art = new Rect2(bounds.Position + new Vector2(4, headerHeight + 4),
            new Vector2(bounds.Size.X - 8, bounds.Size.Y - headerHeight - size - 12));
        if (art.Size.Y > 0)
            DrawCardArt(surface, _layout!.Art, pending.DefineId, pending.ContestType, art, element, alpha);
        surface.DrawString(font, new Vector2(bounds.Position.X + 3, bounds.End.Y - 5), name,
            HorizontalAlignment.Center, width, size, bright);
        foreach (int x in new[] { -1, 1 })
            foreach (int y in new[] { -1, 1 })
            {
                var corner = bounds.GetCenter() + bounds.Size * new Vector2(x, y) * .5f;
                surface.DrawLine(corner, corner - new Vector2(x * 5, 0), bright, 2, true);
                surface.DrawLine(corner, corner - new Vector2(0, y * 5), bright, 2, true);
            }
    }

    private void RefreshContestCards(CombatPresentationEvent? fact)
    {
        if (fact == null || ContestCardsOpacity <= .01f)
        {
            foreach (var card in _contestCards) card.Hide();
            return;
        }
        if (fact.Contest is { } contest)
        {
            int first = IndexOf(contest.Left.NpcId), second = IndexOf(contest.Right.NpcId);
            if (first >= 0 && second >= 0)
            {
                bool firstIsLeft = actors[first].Foot.X <= actors[second].Foot.X;
                PlaceContestCard(firstIsLeft ? contest.Left : contest.Right, 0, contest.WinnerNpcId);
                PlaceContestCard(firstIsLeft ? contest.Right : contest.Left, 1, contest.WinnerNpcId);
                return;
            }
        }
        else if (fact.Damage is { SourceNpcId: int sourceId } damage && (damage.SourceCard ?? fact.Card) is { } source)
        {
            int attacker = IndexOf(sourceId), defender = IndexOf(damage.TargetNpcId);
            if (attacker >= 0 && defender >= 0)
            {
                int side = actors[attacker].Foot.X <= actors[defender].Foot.X ? 0 : 1;
                _contestCards[1 - side].Hide();
                var bounds = ContestCardBounds(attacker, side);
                _contestCards[side].Submit(_layout!.Art, source, damage, _shot?.Exchange?.StrikePoints,
                    bounds, ContestCardsOpacity, side == 0);
                return;
            }
        }
        foreach (var card in _contestCards) card.Hide();
    }

    private void PlaceContestCard(ContestSidePresentation action, int side, int? winner)
    {
        var card = _contestCards[side];
        int index = IndexOf(action.NpcId);
        var bounds = ContestCardBounds(index, side);
        card.Submit(_layout!.Art, action, bounds, ContestCardsOpacity, side == 0,
            _shot!.Progress >= _shot.ContactProgress && winner == action.NpcId);
    }

    private Rect2 ContestCardBounds(int index, int side)
    {
        var actor = actors[index];
        var preferred = _contestCards[side].PreferredSize;
        // 卡面的默认宽高由其场景决定。窄窗口按同一比例收窄，留足正文行高。
        float width = Mathf.Clamp(Size.X * .167f, Math.Min(112, Size.X * .19f), Math.Min(preferred.X, Size.X * .38f));
        float height = preferred.Y * Mathf.Clamp(width / preferred.X, 101f / 132, 1);
        float mid = Mathf.Clamp(ContactAt(_shot!).X, width + 30, Math.Max(width + 30, Size.X - width - 30));
        float inset = actor.Height * .37f + 19;
        float left = side == 0 ? Mathf.Clamp(actor.Foot.X - inset - width, 20, mid - width - 10)
            : Mathf.Clamp(actor.Foot.X + inset, mid + 10, Size.X - width - 20);
        float top = Mathf.Clamp(actor.Foot.Y - actor.Height - height * .62f, 20, Size.Y - height - 18);
        var size = new Vector2(width, height);
        var readyAt = ReadyCardBounds(side, index).GetCenter() - size / 2;
        // 窄窗口的远程接招可能贴近背包。牌面横向搭到背包时提升到其上沿。
        foreach (var pack in _layout!.Packs)
        {
            var container = pack.GetParent<Control>();
            var packStart = InStage(container, Vector2.Zero);
            var packEnd = InStage(container, container.Size);
            if (Math.Min(left, readyAt.X) >= packEnd.X || Math.Max(left, readyAt.X) + width <= packStart.X) continue;
            float abovePack = Math.Max(20, packStart.Y - height - 12);
            top = Math.Min(top, abovePack);
            readyAt.Y = Math.Min(readyAt.Y, abovePack);
        }
        // 牌面从相同的待发位置展开，此后沿该人物的轮廓外侧跟随。
        return new Rect2(readyAt.Lerp(new Vector2(left, top), Smooth(_shot!.Progress, .08f, .26f)), size);
    }

    internal static void DrawCardArt(Control surface, ObserverArtCatalog catalog, string defineId, string type,
        Rect2 area, Color element, float alpha)
    {
        var texture = catalog.Card(defineId);
        if (texture == null)
        {
            DrawContestGlyph(surface, type, area.GetCenter(), Mathf.Min(area.Size.X, area.Size.Y) * .30f,
                new Color(element, alpha * .68f));
            return;
        }
        bool transpose = catalog.CardTranspose(defineId);
        var source = texture.GetSize();
        if (transpose) source = new Vector2(source.Y, source.X);
        if (source.X <= 0 || source.Y <= 0) return;
        var size = source * Mathf.Min(area.Size.X / source.X, area.Size.Y / source.Y);
        surface.DrawTextureRect(texture, new Rect2(area.GetCenter() - size / 2, size), false, new Color(Colors.White, alpha), transpose);
    }

    internal static void DrawContestGlyph(Control surface, string type, Vector2 position, float scale, Color color)
    {
        surface.DrawSetTransform(position, 0, Vector2.One * (scale / 10));
        // 七类图标以轮廓区分，着色只取当前拼点的元素。
        switch (type)
        {
            case "Zhan":
                surface.DrawColoredPolygon(new Vector2[] { new(-8, 9), new(-6, 2), new(3, -8), new(9, -9), new(5, -2), new(0, 3) }, color);
                surface.DrawLine(new Vector2(-8, 3), new Vector2(-1, 9), color, 1.5f, true);
                break;
            case "Da":
                surface.DrawLine(new Vector2(-7, 8), new Vector2(2, -3), color, 2.5f, true);
                surface.DrawColoredPolygon(new Vector2[] { new(-5, -5), new(-1, -10), new(9, -2), new(5, 3) }, color);
                break;
            case "Ci":
                surface.DrawLine(new Vector2(-9, 8), new Vector2(5, -5), color, 1.8f, true);
                surface.DrawColoredPolygon(new Vector2[] { new(9, -9), new(6, 1), new(-1, -6) }, color);
                break;
            case "SheJi":
                surface.DrawArc(new Vector2(-7, 0), 10, -1.27f, 1.27f, 16, color, 1.8f, true);
                surface.DrawLine(new Vector2(-4, -10), new Vector2(-10, 0), color, 1.3f, true);
                surface.DrawLine(new Vector2(-10, 0), new Vector2(-4, 10), color, 1.3f, true);
                surface.DrawLine(new Vector2(-6, 0), new Vector2(9, 0), color, 1.5f, true);
                surface.DrawColoredPolygon(new Vector2[] { new(10, 0), new(5, -3), new(5, 3) }, color);
                break;
            case "Block":
                surface.DrawPolyline(new Vector2[] { new(-8, -7), new(0, -10), new(8, -7), new(7, 3), new(0, 9), new(-7, 3), new(-8, -7) }, color, 1.8f, true);
                surface.DrawLine(new Vector2(0, -6), new Vector2(0, 4), color, 1.3f, true);
                break;
            case "Parry":
                surface.DrawLine(new Vector2(-8, 8), new Vector2(8, -8), color, 2.8f, true);
                surface.DrawLine(new Vector2(-8, -8), new Vector2(8, 8), color, 2.8f, true);
                surface.DrawLine(new Vector2(-9, 2), new Vector2(-2, 9), color, 1.4f, true);
                break;
            case "Dodge":
                surface.DrawPolyline(new Vector2[] { new(-8, -7), new(-2, 0), new(-8, 7) }, color, 1.9f, true);
                surface.DrawPolyline(new Vector2[] { new(-1, -7), new(6, 0), new(-1, 7) }, color, 1.9f, true);
                break;
            default:
                surface.DrawCircle(Vector2.Zero, 4, color);
                break;
        }
        surface.DrawSetTransform(Vector2.Zero);
    }
}
