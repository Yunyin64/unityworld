using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using Xianxia.Client.Templates;

namespace Xianxia.Client.UI.Templates;

/// <summary>Library tile. Missing artwork never changes whether a real card may be selected or dragged.</summary>
public partial class TemplateCardTile : Control
{
    private CardDefine? _card;
    private TemplateCatalog? catalog;
    private Texture2D? _texture;
    private CardTipData? tip;
    private int? occupiedSize;
    private Rect2 ShapeArea => new(6, Size.Y - 25, Size.X * .42f, 22);
    private Rect2 TileArea => new(5, 5, Math.Max(1, Size.X - 10), Math.Max(1, Size.Y - 29));
    private SharedCardFace.Cost[] Fees => _card!.ManaCost.Where(c => c.Value > 0)
        .Select(c => new SharedCardFace.Cost(c.Key, c.Value)).ToArray();
    private bool _transpose, _canDrag, _hovered, _unavailable;
    public event Action<string>? Selected;

    public TemplateCardTile()
    {
        CustomMinimumSize = new Vector2(108, 112);
        MouseFilter = MouseFilterEnum.Stop;
        MouseEntered += () =>
        {
            _hovered = true;
            if (_card != null && tip != null && !GetViewport().GuiIsDragging())
                DetailTips.ShowCard(this, _card.ID, tip);
            QueueRedraw();
        };
        MouseExited += () => { _hovered = false; DetailTips.Hide(this); QueueRedraw(); };
    }

    public void Configure(CardDefine card, Texture2D? texture, bool transpose, bool canDrag, string? unavailableReason = null,
        TemplateCatalog? definitions = null, ObserverArtCatalog? assets = null)
    {
        catalog = definitions;
        _card = card; _texture = texture; _transpose = transpose; _canDrag = canDrag;
        _unavailable = !string.IsNullOrWhiteSpace(unavailableReason);
        tip = Describe(card, texture, assets, catalog, _unavailable);
        occupiedSize = _unavailable ? card.GetSize(id => catalog?.GetShape(id)) : tip.Shape.Count;
        TooltipText = unavailableReason ?? "";
        MouseDefaultCursorShape = canDrag ? CursorShape.PointingHand : CursorShape.Arrow;
        QueueRedraw();
    }

    // 卡库、右栏和背包都从模板目录取定义。仅草稿实例拥有装备绑定和修炼进度。
    internal static CardTipData Describe(CardDefine card, Texture2D? texture, ObserverArtCatalog? assets,
        TemplateCatalog? catalog, bool unavailable, TemplateDraft? draft = null, TemplateCardEntry? entry = null)
    {
        string CardName(string id) => catalog?.GetCard(id) is { } definition ? NameOf(definition) : id;
        string RewardName(CultivationPointDefine node) => node.Type switch
        {
            CultivationPointType.Card => CardName(node.RefId),
            CultivationPointType.Modifier => string.Join("，", node.StatModifiers.Select(item =>
                DetailTips.StatAmount(item.StatId, item.Type, item.Value, catalog?.GetStat(item.StatId)?.DisplayName))),
            _ => PlayerLoadoutAttributes.RewardName(node)
        };

        // 无效条目仍可选中查看和修正，不对损坏的卡形调用 GetShape。
        List<BackpackCell> shape = [];
        if (!unavailable)
        {
            shape = catalog == null ? card.GetShape() : card.GetShape(catalog.GetShape);
            if (entry != null && entry.Rotation != BackpackRotation.None)
                shape = BackpackCoordinates.Rotate(shape, shape, entry.Rotation);
        }
        var data = CardTipData.Definition(card, texture, assets, shape,
            unavailable ? null : catalog?.GetCultivation(card.ID), RewardName,
            points: entry?.GongFaProgress, findShape: id => catalog?.GetShape(id));
        if (entry == null) return data;

        var parent = entry.ParentEntryId is { } source ? draft?.Entries.Find(item => item.EntryId == source) : null;
        var equip = (entry.EquipDefineId ?? parent?.EquipDefineId) is { } equipId ? catalog?.GetEquip(equipId) : null;
        return data with
        {
            Source = parent == null ? "" : CardName(parent.CardDefineId),
            Forms = entry.EquipDefineId != null && equip != null ? string.Join("、", equip.FormListBase.Select(CardName)) : "",
            Equipment = equip == null ? null : new(equip.AttackBase, equip.DefendBase, equip.SpeedBase),
            IsVital = entry.IsVital
        };
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (_card != null && @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        { Selected?.Invoke(_card.ID); AcceptEvent(); }
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (!_canDrag || _unavailable || _card == null) return default;
        DetailTips.Hide(this);
        var shape = catalog == null ? _card.GetShape(out var expansion) : _card.GetShape(catalog.GetShape, out expansion);
        if (shape.Count == 0) return default;
        BackpackCell? grab = null;
        var (content, grid, _) = SharedCardFace.ProjectTile(GetThemeDefaultFont(), TileArea, shape, Fees);
        bool thumbnail = ShapeArea.HasPoint(atPosition);
        if (thumbnail || content.HasPoint(atPosition))
        {
            if (thumbnail) grid = BackpackHexGrid.FitCells(ShapeArea, shape.Select(BackpackHexGrid.Local), 14);
            var (q, r) = BackpackCoordinates.ToAxial(grid.Hit(atPosition));
            grab = new(q, r);
            if (!shape.Contains(grab.Value)) return default;
        }
        return BackpackDragPreview.Start(this, new() { ["kind"] = "card", ["id"] = _card.ID },
            shape, expansion, BackpackRotation.None, grab);
    }

    public override void _ExitTree() => DetailTips.Hide(this);

    internal void ResetForPool()
    {
        Selected = null;
        _card = null;
        catalog = null;
        _texture = null;
        tip = null;
        occupiedSize = null;
        TooltipText = "";
        _transpose = _canDrag = _hovered = _unavailable = false;
        MouseDefaultCursorShape = CursorShape.Arrow;
    }

    public override void _Draw()
    {
        if (_card == null) return;
        DrawStyleBox(GameBootstrap.Assets.UiStyle(_hovered ? "keyword_selected" : "keyword"), new Rect2(Vector2.Zero, Size));
        SharedCardFace.DrawTile(this, TileArea, NameOf(_card), _texture, _transpose, tip?.Shape ?? [], Fees, _hovered);
        var font = GetThemeDefaultFont();
        string size = occupiedSize is { } cellCount ? $"{cellCount} 格" : "";
        string status = _unavailable ? (size.Length > 0 ? $"{size} · 不可用" : "不可用") : size;
        if (tip?.Shape is { Count: > 0 } shape)
        {
            var body = shape.Select(BackpackHexGrid.Local).ToArray();
            var grid = BackpackHexGrid.FitCells(ShapeArea, body, 14);
            foreach (var cell in body) grid.Draw(this, cell, UiPalette.Get("template.tile"), UiPalette.Get("template.occupied"), .8f, .6f);
        }
        DrawString(font, new Vector2(5, Size.Y - 7), status,
            _unavailable ? HorizontalAlignment.Center : HorizontalAlignment.Right, Size.X - 15, 13, UiPalette.Get("text.muted"));
        if (!_canDrag) DrawRect(new Rect2(Vector2.Zero, Size), UiPalette.Get("template.unavailable"));
    }

    internal static string NameOf(CardDefine card) => string.IsNullOrWhiteSpace(card.DisplayName) ? card.ID : card.DisplayName;
}
