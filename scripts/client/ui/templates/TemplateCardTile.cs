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
    private bool _transpose, _canDrag, _hovered, _unavailable;
    private readonly StyleBoxFlat _normal = TemplateEditorSkin.Flat(new Color("D5C59E"), new Color("9D8D65"), 1, 5);
    private readonly StyleBoxFlat _hover = TemplateEditorSkin.Flat(new Color("E2D4AE"), new Color("668A68"), 2, 5);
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
        List<BackpackCell> shape = [];
        if (!_unavailable)
            shape = catalog == null ? card.GetShape() : card.GetShape(catalog.GetShape);
        occupiedSize = _unavailable ? card.GetSize(id => catalog?.GetShape(id)) : shape.Count;
        tip = CardTipData.Definition(card, texture, assets, shape, catalog?.GetCultivation(card.ID),
            node => catalog?.GetCard(node.RefId)?.DisplayName ?? node.RefId);
        TooltipText = unavailableReason ?? "";
        MouseDefaultCursorShape = canDrag ? CursorShape.PointingHand : CursorShape.Arrow;
        QueueRedraw();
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
        BackpackCell? grab = null;
        if (ShapeArea.HasPoint(atPosition))
        {
            var grid = BackpackHexGrid.FitCells(ShapeArea, shape.Select(BackpackHexGrid.Local), 14);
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
        DrawStyleBox(_hovered ? _hover : _normal, new Rect2(Vector2.Zero, Size));
        var content = new Rect2(5, 5, Math.Max(1, Size.X - 10), Math.Max(1, Size.Y - 29));
        Color tileColor = _card.ManaCost.Keys.FirstOrDefault() is { } element
            ? ObserverArtCatalog.ElementColor(element).Lerp(new Color("54655B"), 0.65f)
            : new Color("6F7563");
        DrawRect(content, tileColor);
        var font = GetThemeDefaultFont();
        if (_texture != null)
        {
            TemplateEditorSkin.DrawFit(this, _texture, new Rect2(content.Position + new Vector2(5, 22), content.Size - new Vector2(10, 25)), _transpose, _canDrag ? 1 : 0.55f);
            DrawString(font, content.Position + new Vector2(4, 17), ShortName(NameOf(_card), 8), HorizontalAlignment.Center, content.Size.X - 8, 15, new Color("FFF2D0"));
        }
        else
        {
            string title = NameOf(_card);
            int count = Math.Max(3, (int)(content.Size.X / 17));
            var lines = Enumerable.Range(0, Math.Min(3, (title.Length + count - 1) / count)).Select(i =>
                title.Substring(i * count, Math.Min(count, title.Length - i * count))).ToArray();
            for (int i = 0; i < lines.Length; i++)
                DrawString(font, new Vector2(content.Position.X + 3, content.GetCenter().Y - (lines.Length - 1) * 10 + i * 21 + 5),
                    lines[i], HorizontalAlignment.Center, content.Size.X - 6, 17, new Color("FFF2D0"));
        }
        string size = occupiedSize is { } cellCount ? $"{cellCount} 格" : "";
        string status = _unavailable ? (size.Length > 0 ? $"{size} · 不可用" : "不可用") : size;
        if (tip?.Shape is { Count: > 0 } shape)
        {
            var body = shape.Select(BackpackHexGrid.Local).ToArray();
            var grid = BackpackHexGrid.FitCells(ShapeArea, body, 14);
            foreach (var cell in body) grid.Draw(this, cell, new Color("597968"), new Color("385c50"), .8f, .6f);
        }
        DrawString(font, new Vector2(5, Size.Y - 7), status,
            _unavailable ? HorizontalAlignment.Center : HorizontalAlignment.Right, Size.X - 15, 13, new Color("4B4C35"));
        if (!_canDrag) DrawRect(new Rect2(Vector2.Zero, Size), new Color("6F716B28"));
    }

    internal static string NameOf(CardDefine card) => string.IsNullOrWhiteSpace(card.DisplayName) ? card.ID : card.DisplayName;
    internal static string ShortName(string value, int count) => value.Length > count ? value[..Math.Max(1, count - 1)] + "…" : value;
}
