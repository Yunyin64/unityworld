using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

/// <summary>两侧卡栏与中央格盘使用相同的形状、命中和拖放逻辑。</summary>
public partial class PlayerLoadoutGrid : Control
{
    private static readonly Color Soul = UiPalette.Get("status.accent");
    private Texture2D Portrait => GameBootstrap.Assets.UiImage("loadout.actor");
    private Texture2D? maskSource;
    private Bitmap? portraitMask;

    private PlayerCardLoadout owner = null!;
    private string zone = "";
    private PlayerLoadoutView? layout;
    // 编辑只保存实例对应的草稿对象。悬停、卸下、拖动和判重均查询公共盘面的同一份占格。
    private readonly Dictionary<string, PlayerLoadoutCardView> byKey = new();
    private int columns = PlayerCardLoadout.ShelfWidth;
    private int? previewCard;
    private int? revealedCard;
    private bool needsEdge;
    private Vector2I[] preview = [];
    private bool previewValid;
    private Vector2I[] expansionPreview = [];
    private bool expansionAttached;

    internal int Rows { get; private set; } = 6;
    private bool IsBoard => zone == "board";
    private Rect2 boardBounds = new(Vector2.Zero, BackpackHexGrid.Extent(8, 8));
    private const float NotesHeight = 62;
    internal float FitCellWidth(Vector2 span) => Math.Max(1, Math.Min(BoardSize.X / span.X, BoardSize.Y / span.Y));
    private float DefaultCellWidth => FitCellWidth(boardBounds.Size);
    private Vector2 contentSpan;
    private Vector2 BoardSize => new(Size.X, Math.Max(0, Size.Y - NotesHeight));
    // 以真实轮廓限制倍率，给边缘落点留出余量，不把逻辑盘的空白算进去。
    private float MaxZoom => Mathf.Clamp(Math.Min(BoardSize.X / (contentSpan.X + .6f),
        BoardSize.Y / (contentSpan.Y + .6f)) / DefaultCellWidth, 1, 1.6f);
    private BackpackView surface = null!;
    private float Unit => Grid.Width;
    private Vector2 Extent => BackpackHexGrid.Extent(columns, Rows);
    private BackpackHexGrid Grid => surface.Grid;

    private BackpackHexGrid FitGrid()
    {
        if (!IsBoard) return new(Vector2.Zero, Math.Min(owner.ShelfCellWidth, Math.Max(1, Size.X / Extent.X)));
        float width = DefaultCellWidth;
        return new(BoardSize / 2 - boardBounds.GetCenter() * width, width, layout?.MainOrigin.Y ?? 0);
    }

    private Vector2I Dantian => layout == null ? Vector2I.Zero : Point(layout.Dantian);
    private Vector2 Socket => Grid.Center(new(Dantian.X, Dantian.Y));
    private float SocketRadius => Math.Max(18, Unit * .92f);

    // 剪影和拖放共用位置。重新设计人物比例时，只在当代资源中校准丹田锚点。
    private Rect2 PortraitRect
    {
        get
        {
            var center = Socket;
            float anchor = GameBootstrap.Assets.UiLayout("methodAnchorY");
            float fit = Math.Min(center.Y / anchor, (Size.Y - 60 - center.Y) / (1 - anchor));
            float side = Math.Max(0, Math.Min(Math.Max(columns, Rows) * Unit * 1.18f, fit));
            return new Rect2(center - new Vector2(side * .5f, side * anchor), new Vector2(side, side));
        }
    }

    private bool HitsEmptyBoard(Vector2 point)
    {
        if (point.DistanceTo(Socket) <= SocketRadius) return true;
        var rect = PortraitRect;
        if (!rect.HasArea() || !rect.HasPoint(point)) return false;
        // 首次拖入时建立透明度掩码，排除图片边角的留白。读不到像素时仍按绘制范围接收。
        if (portraitMask == null || maskSource != Portrait)
        {
            using var image = Portrait.GetImage();
            if (image == null || image.IsEmpty()) return true;
            maskSource = Portrait;
            portraitMask = new Bitmap();
            portraitMask.CreateFromImageAlpha(image, .1f);
        }
        var pixel = (point - rect.Position) / rect.Size * (Vector2)portraitMask.GetSize();
        return portraitMask.GetBit((int)pixel.X, (int)pixel.Y);
    }

    internal void Configure(PlayerCardLoadout window, string area)
    {
        owner = window;
        zone = area;
        surface = GetNode<BackpackView>("BoardSurface");
        surface.Configure(owner.Art, FitGrid);
        surface.IsShelf = !IsBoard;
        surface.EnableEditing(this);
        surface.EditorInput = EditInput;
        surface.OpenDetails = piece =>
        {
            if (byKey.TryGetValue(piece.Key, out var card)) owner.ShowDetails(surface, card, true);
        };
        if (IsBoard)
        {
            surface.ZoomLimit = () => MaxZoom;
            surface.DrawBackground += DrawPortrait;
        }
        surface.DrawOverlay += DrawEditing;
        Resized += ResizeGrid;
        surface.MouseExited += () =>
        {
            preview = [];
            expansionPreview = [];
            surface.QueueRedraw();
        };
    }

    internal void HideDetails()
    {
        surface?.ClearHover();
        DetailTips.Hide(this);
    }

    internal void SetBoard(PlayerLoadoutView value)
    {
        layout = value;
        columns = value.BoardWidth;
        Rows = value.BoardHeight;
        BindCards(value.Cards.Where(card => card.BoardPosition.HasValue));
        var pieces = value.BoardPieces(owner.ActorId!.Value, owner.Describe);
        // 逻辑盘含长卡拖放余量；仅在换布局时计算显示轮廓，拖动中保持坐标稳定。
        var basis = new BackpackHexGrid(Vector2.Zero, 1, value.MainOrigin.Y);
        var cells = value.FieldCells.Select(cell => new Vector2I(cell.X, cell.Y)).ToHashSet();
        bool hasReserve = false;
        foreach (var piece in pieces.Where(piece => piece.Face.IsReserve))
        {
            hasReserve = true;
            cells.UnionWith(piece.Cells.Select(c => new Vector2I(c.X, c.Y)));
        }
        if (cells.Count == 0) cells.Add(Dantian);
        // 格数按含端点的坐标范围计；中心按实际错行外框计，避免偏心或负坐标被截断。
        var min = cells.First();
        var max = min;
        var bounds = basis.Box(new(min.X, min.Y));
        foreach (var cell in cells)
        {
            min = min.Min(cell);
            max = max.Max(cell);
            bounds = bounds.Merge(basis.Box(new(cell.X, cell.Y)));
        }
        contentSpan = bounds.Size;
        int extra = hasReserve ? 1 : 3;
        var span = BackpackHexGrid.Extent(max.X - min.X + 1 + extra, max.Y - min.Y + 1 + extra);
        boardBounds = new(bounds.GetCenter() - span / 2, span);
        surface.Present(value.BoardField(), pieces);
        ResizeGrid();
    }

    internal void SetShelf(IReadOnlyList<PlayerLoadoutCardView> cards, PlayerLoadoutCategory category)
    {
        var filtered = category == PlayerLoadoutCategory.All ? cards : cards.Where(card => category switch
        {
            PlayerLoadoutCategory.Pill or PlayerLoadoutCategory.Accessory or PlayerLoadoutCategory.Material or PlayerLoadoutCategory.SpiritStone
                => card.Card?.GetKeywords().Contains(category.ToString()) == true,
            _ => card.Category == category
        });
        var shelf = filtered.Where(card => card.ShelfPosition.HasValue)
            .Select(card => card with { Rotation = card.ShelfRotation }).ToArray();
        BindCards(shelf);
        var pieces = shelf.Select(card => card.Piece(owner.ActorId!.Value, card.ShelfPosition!.Value,
            default, false, true, owner.Describe)).ToArray();
        columns = shelf.Select(card => card.ShelfColumns).DefaultIfEmpty(PlayerCardLoadout.ShelfWidth).Max();
        // 保留一行空位用于向下拖放。
        Rows = Math.Max((48 + columns - 1) / columns,
            pieces.SelectMany(piece => piece.Cells).Select(cell => cell.Y + 2).DefaultIfEmpty(0).Max());
        if (revealedCard is int id && !byKey.ContainsKey(owner.TipKey(id))) revealedCard = null;
        surface.SelectedKey = revealedCard is int key ? owner.TipKey(key) : null;
        var cells = Enumerable.Range(0, columns * Rows).Select(i => new BackpackCell(i % columns, i / columns)).ToArray();
        surface.Present(cells, pieces);
        ResizeGrid();
    }

    internal void RevealCard(int id)
    {
        revealedCard = id;
        surface.SelectedKey = owner.TipKey(id);
        // 换页会改变卡栏高度，等容器重新排版后再使用真实占格定位。
        Callable.From(ScrollToRevealedCard).CallDeferred();
        surface.QueueRedraw();
    }

    private void ScrollToRevealedCard()
    {
        if (revealedCard is not int id || !IsVisibleInTree() || GetParent() is not ScrollContainer scroll) return;
        var boxes = surface.FindByKey(owner.TipKey(id))?.Cells.Select(Grid.Box).ToArray() ?? [];
        if (boxes.Length == 0) return;
        var bounds = boxes.Aggregate((a, b) => a.Merge(b));
        var height = scroll.GetVScrollBar().Page;
        if (bounds.Position.Y < scroll.ScrollVertical || bounds.End.Y > scroll.ScrollVertical + height)
            scroll.ScrollVertical = Math.Max(0, Mathf.RoundToInt(bounds.GetCenter().Y - (float)height / 2));
    }

    internal void ResizeGrid()
    {
        if (IsBoard)
        {
            var notes = GetNode<Control>("%BoardNotes");
            owner.RefreshShelfSizes();
            notes.Position = new Vector2(0, Size.Y - NotesHeight + 5);
            notes.Size = new Vector2(Size.X, 0);
        }
        else
        {
            // 侧栏格宽还取决于中央丹田的尺寸，侧栏自身不一定触发 Resized。
            surface.Refit();
            var minimum = new Vector2(0, Extent.Y * Unit);
            if (!CustomMinimumSize.IsEqualApprox(minimum)) CustomMinimumSize = minimum;
            if (revealedCard.HasValue) Callable.From(ScrollToRevealedCard).CallDeferred();
        }
        surface.QueueRedraw();
    }

    private void BindCards(IEnumerable<PlayerLoadoutCardView> cards)
    {
        byKey.Clear();
        preview = [];
        expansionPreview = [];
        foreach (var card in cards) byKey.Add(owner.TipKey(card.Id), card);
    }

    private static Vector2I Point(BackpackPosition position) => new(position.X - 1, position.Y - 1);
    private IEnumerable<Vector2I> Cells(PlayerLoadoutCardView card, Vector2I anchor)
    {
        var body = card.Shape;
        return body.Count == 0 ? [] : BackpackCoordinates.GetCells(new(anchor.X, anchor.Y), body, body, layout?.MainOrigin ?? default)
            .Select(cell => new Vector2I(cell.X, cell.Y));
    }

    private bool InGrid(Vector2 point) => !IsBoard || new Rect2(Vector2.Zero, BoardSize).HasPoint(point);

    private Vector2I Hit(Vector2 point)
    {
        var cell = Grid.Hit(point);
        return new(cell.X, cell.Y);
    }

    private PlayerLoadoutCardView? AtCell(Vector2I cell) =>
        surface.Find(new BackpackCell(cell.X, cell.Y)) is { } piece ? byKey.GetValueOrDefault(piece.Key) : null;

    private PlayerLoadoutCardView? CardAt(Vector2 position) =>
        InGrid(position) && Unit > 0 ? AtCell(Hit(position)) : null;

    // 盘面负责通用的悬停、左键和缩放。紫府只处理卸下、拆分和新卡定位。
    private bool EditInput(InputEventMouse input)
    {
        if (input is not InputEventMouseButton { Pressed: true } button) return false;
        if (revealedCard.HasValue)
        {
            revealedCard = null;
            surface.SelectedKey = null;
            surface.QueueRedraw();
        }
        if (button.ButtonIndex != MouseButton.Right) return false;
        if (CardAt(button.Position) is { } hit)
        {
            if (button.ShiftPressed) owner.ShowSplit(hit);
            else owner.TakeOff(hit);
        }
        return true;
    }

    /// <summary>使用公共背包的命中结果开始一次紫府拖动。</summary>
    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (!InGrid(atPosition) || Unit <= 0 || owner.ActorId is not int actorId) return default;
        var hit = Grid.Hit(atPosition);
        if (surface.Find(hit) is not { } piece || !byKey.TryGetValue(piece.Key, out var card) ||
            IsBoard && card.Id == layout?.MainCardId || card.Card?.IsFixed == true && card.BoardPosition.HasValue)
            return default;
        // 直接从画在屏幕上的格序还原抓取格，跨奇偶行时不能直接减行列。
        int index = 0;
        while (index < piece.Cells.Count && piece.Cells[index] != hit) index++;
        if (index == piece.Cells.Count) return default;
        surface.MovingKey = owner.TipKey(card.Id);
        surface.QueueRedraw();
        return BackpackDragPreview.Start(surface, new()
        {
            ["player_loadout_actor"] = actorId,
            ["player_loadout_card"] = card.Id,
            ["source"] = zone
        }, card.InitialShape, card.InitialExpansion, card.Rotation, card.Shape[index], Unit);
    }

    private bool ReadDrop(Vector2 point, Variant data, out int id, out Vector2I anchor, out bool atDantian)
    {
        id = 0;
        anchor = default;
        atDantian = false;
        if (!InGrid(point) || Unit <= 0 || data.VariantType != Variant.Type.Dictionary) return false;
        var payload = data.AsGodotDictionary();
        if (!payload.ContainsKey("player_loadout_actor") || !payload.ContainsKey("player_loadout_card") ||
            !payload.ContainsKey("grab") || !payload.ContainsKey("source")) return false;
        id = payload["player_loadout_card"].AsInt32();
        if (!owner.CanUsePayload(payload["player_loadout_actor"].AsInt32(), id, zone) ||
            !IsBoard && payload["source"].AsString() == "board") return false;
        var card = owner.FindCard(id);
        if (card == null) return false;
        // 空盘没有可命中的有效格。先判断画面上的人物，再把合法功法吸附到丹田。
        if (IsBoard && layout is { MainCardId: null })
        {
            if (!card.IsGongFa || !HitsEmptyBoard(point) ||
                GongFaMgr.Instance.GetById(id) is not { } book || book.DefineId != card.DefineId ||
                CultivationDefineMgr.Instance.Get(book.DefineId) == null) return false;
            atDantian = true;
            anchor = Dantian;
            return true;
        }
        var hit = Hit(point);
        if (hit.X < 0 || hit.Y < 0 || hit.X >= columns || hit.Y >= Rows) return false;
        // 已有主功法时只接受其实际占格，保留多格功法外接框里的空位。
        if (IsBoard && card.IsGongFa && AtCell(hit) is { } placed && placed.Id == layout?.MainCardId)
        {
            atDantian = true;
            anchor = Dantian;
            return true;
        }
        var grab = payload["grab"].AsVector2I();
        var shape = (card with { Rotation = BackpackDragPreview.RotationOf(data, card.Rotation) }).Shape;
        if (!shape.Contains(new(grab.X, grab.Y))) return false;
        anchor = Point(BackpackDragPreview.GrabAnchor(new(hit.X, hit.Y), shape, layout?.MainOrigin ?? default, data));
        return true;
    }

    /// <summary>查看紫府草稿中某个落点的占格和冲突。</summary>
    public override bool _CanDropData(Vector2 atPosition, Variant data) =>
        PreviewDrop(atPosition, data, out _, out _, out _, out _);

    private bool PreviewDrop(Vector2 atPosition, Variant data, out int id, out Vector2I anchor, out bool atDantian,
        out (bool Success, List<string> Issues)? preparation)
    {
        bool accepts = ReadDrop(atPosition, data, out id, out var dropAnchor, out atDantian);
        anchor = dropAnchor;
        preparation = null;
        if (accepts) BackpackDragPreview.TrackTarget(data, surface, Unit);
        previewCard = accepts ? id : null;
        previewValid = false;
        preview = [];
        expansionPreview = [];
        expansionAttached = false;
        if (accepts && owner.FindCard(id) is { } card)
        {
            var rotation = atDantian
                ? BackpackRotation.None
                : BackpackDragPreview.RotationOf(data, card.Rotation);
            card = card with { Rotation = rotation };
            preview = Cells(card, dropAnchor).ToArray();
            var attachment = layout?.GetVitalPreview(card, new(dropAnchor.X + 1, dropAnchor.Y + 1));
            expansionAttached = attachment.HasValue;
            if (attachment is { } joined)
                expansionPreview = joined.Expansion.Select(cell => new Vector2I(cell.X, cell.Y)).ToArray();
            else if (layout?.CanPreviewVital(card) == true)
                expansionPreview = BackpackCoordinates.GetCells(new(dropAnchor.X, dropAnchor.Y), card.Shape, card.ExpansionCells, layout.MainOrigin)
                    .Select(cell => new Vector2I(cell.X, cell.Y)).ToArray();
            // 拿掉旧本命再加上本次接合，普通上场和贴边备战都按候选格判断。
            bool fitsBoard = !IsBoard;
            if (IsBoard && !atDantian && layout != null && layout.CanChangeVitalSpace(card, attachment, out var candidateField))
            {
                var cells = preview.Select(cell => new BackpackCell(cell.X, cell.Y)).ToArray();
                fitsBoard = cells.All(candidateField.Contains);
                if (!fitsBoard && !card.IsEquipmentForm && !cells.Any(candidateField.Contains))
                {
                    preparation = ValidationMgr.Instance!.Backpack.ValidatePreparationPlacement(candidateField, cells, layout.MainOrigin);
                    fitsBoard = preparation.Value.Success;
                }
            }
            previewValid = atDantian ||
                fitsBoard && preview.All(cell => cell.X >= 0 && cell.Y >= 0 && cell.X < columns && cell.Y < Rows &&
                    (AtCell(cell) is not { } item || item.Id == card.Id)) &&
                (!expansionAttached || expansionPreview.All(cell => AtCell(cell) is not { } item || item.Id == card.Id || item.IsField));
        }
        needsEdge = preparation is { Success: false };
        surface.QueueRedraw();
        return accepts;
    }

    /// <summary>按确认时的朝向提交给紫府草稿。</summary>
    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (PreviewDrop(atPosition, data, out int id, out var anchor, out bool atDantian, out var preparation))
        {
            if (previewValid)
                owner.Place(id, new BackpackPosition(anchor.X + 1, anchor.Y + 1), zone,
                    atDantian ? BackpackRotation.None : BackpackDragPreview.RotationOf(data), atDantian);
            else if (preparation.HasValue && !preparation.Value.Success)
            {
                ValidationMgr.Instance!.Validate("摆放备战卡", () => preparation.Value);
                owner.ShowPlacementConflict(needsEdge: true);
            }
            else owner.ShowPlacementConflict(onMain: IsBoard && layout?.MainCardId is int mainId &&
                preview.Any(cell => AtCell(cell)?.Id == mainId));
        }
        preview = [];
        surface.QueueRedraw();
    }

    /// <summary>完成或取消拖动后撤掉落点预览。</summary>
    public override void _Notification(int what)
    {
        if (what != NotificationDragEnd) return;
        if (surface == null) return;
        surface.MovingKey = null;
        previewCard = null;
        preview = [];
        expansionPreview = [];
        surface.QueueRedraw();
    }

    private Rect2 Box(Vector2I cell) => Grid.Box(new(cell.X, cell.Y));

    internal Vector2 GetCellCenter(BackpackPosition position) => Box(Point(position)).GetCenter();

    private void DrawPortrait()
    {
        if (layout == null) return;
        surface.DrawTextureRect(Portrait, PortraitRect, false,
            new Color(Colors.White, layout.MainCardId.HasValue ? .28f : .94f));
        if (!layout.MainCardId.HasValue) DrawSocket();
    }

    private void DrawEditing()
    {
        var grid = Grid;
        if (IsBoard && layout?.MainCardId == null)
        {
            if (previewValid && preview.Length > 0) SharedCardFace.Landing(surface, grid, new(Dantian.X, Dantian.Y), true);
            return;
        }
        if (layout?.Scan is { } scan)
        {
            var last = preview.Length == 0 ? surface.Hovered?.LastCell :
                scan.Last(preview.Select(c => new BackpackCell(c.X - layout.FieldOffset.X, c.Y - layout.FieldOffset.Y)));
            scan.Draw(surface, grid, layout.FieldOffset, last);
        }
        if (preview.Length != 0) DrawPreview(grid);
    }

    private void DrawPreview(BackpackHexGrid grid)
    {
        bool Outside(Vector2I c) => c.X < 0 || c.Y < 0 || c.X >= columns || c.Y >= Rows;
        bool Overlap(Vector2I c) => AtCell(c) is { } item && item.Id != previewCard;
        bool ExpansionBlocked(Vector2I c) => expansionAttached && Overlap(c) && AtCell(c)?.IsField == false;
        foreach (var cell in expansionPreview)
        {
            if (!previewValid && ExpansionBlocked(cell))
                SharedCardFace.Landing(surface, grid, new(cell.X, cell.Y), false, "重叠");
            else grid.Draw(surface, new(cell.X, cell.Y), expansionAttached ? new Color(Soul, .24f) : default, Soul, 1.5f, 2);
        }
        // 只标识原校验给出的结果，不以可视范围代替上场/贴边备战判定。
        bool overlap = !previewValid && (preview.Any(Overlap) || expansionPreview.Any(ExpansionBlocked));
        bool overflow = !previewValid && preview.Any(Outside);
        foreach (var cell in preview)
        {
            if (Outside(cell)) continue;
            string issue = previewValid ? "" : Overlap(cell) ? "重叠" : overlap ? "" :
                overflow ? "越界" : needsEdge ? "贴边" : "冲突";
            SharedCardFace.Landing(surface, grid, new(cell.X, cell.Y), previewValid, issue);
        }
    }

    private void DrawSocket()
    {
        // 引导标记随主功法装入而消失，拖放仍按实际丹田及人物命中范围判断。
        var size = Vector2.One * SocketRadius * GameBootstrap.Assets.UiLayout("methodSize");
        surface.DrawTextureRect(GameBootstrap.Assets.UiImage("loadout.method"), new Rect2(Socket - size / 2, size), false);
    }
}
