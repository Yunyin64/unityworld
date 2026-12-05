using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using Xianxia.Client.Templates;
using static Xianxia.Client.UI.Templates.TemplateEditorWidgets;

namespace Xianxia.Client.UI.Templates;

/// <summary>卡库负责搜索、筛选与卡牌条目；选择和刷新请求交给所属的编辑页面。</summary>
public partial class TemplateCardLibraryPanel : Panel
{
    private readonly CardLibraryFilter _filter = new();
    private readonly List<string> _elements = new();
    private readonly List<ClientAssetPool.Lease<TemplateCardTile>> cardTiles = new();
    private IReadOnlyList<CardDefine> _definitions = Array.Empty<CardDefine>();
    private TemplateCatalog? _catalog;
    private ObserverArtCatalog? _art;
    private bool _canDrag;
    private double _searchDelay = -1;
    private Label _count = null!;
    private LineEdit _search = null!;
    private Button keywordFilter = null!;
    private const string AllKeywords = "全部关键词";
    private HFlowContainer _cards = null!;
    private OptionButton _element = null!, _size = null!, _compatibility = null!;

    internal event Action? AuthoringToggled;
    public event Action? RequestedRefresh;
    public event Action<string>? CardSelected;

    public override void _Ready()
    {
        _count = GetNode<Label>("%CardCount");
        _search = GetNode<LineEdit>("%CardSearch");
        keywordFilter = GetNode<Button>("%KeywordFilter");
        BindKeywordMenu(keywordFilter, () => _catalog?.KeywordIds ?? Array.Empty<string>(),
            _filter.Keywords, AllKeywords, id => _catalog?.GetKeyword(id), RefreshResults);
        _cards = GetNode<HFlowContainer>("%CardList");
        _element = GetNode<OptionButton>("%ElementFilter");
        _size = GetNode<OptionButton>("%SizeFilter");
        _compatibility = GetNode<OptionButton>("%CompatibilityFilter");

        // 目录加载前清除场景中的示意卡片和计数。
        Clear(_cards);
        _count.Text = "";
        SetProcess(false);

        GetNode<Button>("%ToggleAuthoring").Pressed += () => AuthoringToggled?.Invoke();
        GetNode<Button>("%RefreshLibrary").Pressed += () => RequestedRefresh?.Invoke();
        GetNode<Button>("%ClearFilters").Pressed += ClearFilters;
        _search.TextChanged += text =>
        {
            _filter.Text = text;
            _searchDelay = 0.18;
            SetProcess(true);
        };
        _element.ItemSelected += index =>
        {
            if (index < 0 || index >= _elements.Count) return;
            _filter.Element = _elements[(int)index];
            RefreshResults();
        };
        _size.ItemSelected += index =>
        {
            _filter.Size = index == 0 ? null : _size.GetItemId((int)index);
            RefreshResults();
        };
        _compatibility.AddItem("全部状态");
        _compatibility.AddItem("可装配");
        _compatibility.ItemSelected += index =>
        {
            _filter.OnlyAvailable = index == 1;
            RefreshResults();
        };
    }

    /// <summary>一次绑定使用同一代目录数据；切换草稿或重载目录时保留当前筛选。</summary>
    public void Bind(TemplateCatalog catalog, ObserverArtCatalog art, bool canDrag)
    {
        _catalog = catalog;
        _definitions = catalog.Cards;
        _art = art;
        _canDrag = canDrag;
        RefreshFilters();
        RefreshResults();
    }

    public IReadOnlyList<string> ReconcileFilters(TemplateCatalog catalog) =>
        CardLibraryQuery.Reconcile(_filter, catalog.Cards, catalog.KeywordIds, catalog);

    /// <summary>形状库下方的扩展数据表单挂载点，由当前制卡草稿决定内容。</summary>
    internal VBoxContainer AuthoringSections => GetNode<VBoxContainer>("%AuthoringSections");

    public override void _Process(double delta)
    {
        _searchDelay -= delta;
        if (_searchDelay <= 0) RefreshResults();
    }

    /// <summary>交还本卡库当前使用的卡面，供下一场景复用。</summary>
    public override void _ExitTree() => ReturnTiles();

    private void ReturnTiles()
    {
        foreach (var lease in cardTiles)
        {
            var tile = lease.Instance;
            tile.GetParent()?.RemoveChild(tile);
            lease.Dispose();
        }
        cardTiles.Clear();
    }

    private void ClearFilters()
    {
        _filter.Clear();
        _search.Text = "";
        RefreshFilters();
        RefreshResults();
    }

    private void RefreshFilters()
    {
        SetKeywordMenuText(keywordFilter, _filter.Keywords, AllKeywords, id => _catalog?.GetKeyword(id));

        _elements.Clear();
        _elements.Add("");
        _elements.Add(CardLibraryFilter.NoCost);
        _element.Clear();
        _element.AddItem("全部元素");
        _element.AddItem("无灵元需求");
        foreach (string id in _definitions.SelectMany(card => card.ManaCost.Keys).Distinct().OrderBy(id => id, StringComparer.Ordinal))
        {
            _elements.Add(id);
            _element.AddItem(ObserverArtCatalog.CostName(id));
        }
        _element.Select(Math.Max(0, _elements.IndexOf(_filter.Element)));

        _size.Clear();
        _size.AddItem("不限", 0);
        foreach (var size in _definitions.Select(card => card.GetSize(id => _catalog?.GetShape(id))).OfType<int>().Distinct().Order())
        {
            _size.AddItem($"{size} 格", size);
            if (_filter.Size == size) _size.Select(_size.ItemCount - 1);
        }
        _compatibility.Select(_filter.OnlyAvailable ? 1 : 0);
    }

    private void RefreshResults()
    {
        SetProcess(false);
        if (_art == null || _catalog == null) return;
        ReturnTiles();
        Clear(_cards);
        var matches = CardLibraryQuery.Search(_definitions, _filter, _catalog);
        _count.Text = $"{matches.Count} 张";
        foreach (var card in matches)
        {
            var lease = GameBootstrap.AssetInstances.Rent(nameof(TemplateCardTile),
                static () => new TemplateCardTile { CustomMinimumSize = new(118, 95) },
                static cardTile => cardTile.ResetForPool(), static cardTile => cardTile.QueueFree())!;
            cardTiles.Add(lease);
            var tile = lease.Instance;
            tile.Configure(card, _art.Card(card.ID), _art.CardTranspose(card.ID), _canDrag,
                CardLibraryQuery.UnavailableReason(card, _catalog), _catalog, _art);
            tile.Selected += id => CardSelected?.Invoke(id);
            _cards.AddChild(tile);
        }
        if (matches.Count == 0)
            FlowText(_cards, "没有符合条件的卡牌，可清空筛选。", 17);
    }

    internal void ShowShapeLibrary(IReadOnlyList<ShapeDefine>? shapes)
    {
        GetNode<Control>("%CatalogControls").Visible = shapes == null;
        GetNode<Control>("%ShapeControls").Visible = shapes != null;
        GetNode<Label>("%CardHeading").Text = shapes == null ? "卡牌库" : "形状库";
        _count.Visible = shapes == null;
        GetNode<Button>("%ToggleAuthoring").Text = shapes == null ? "新增卡牌" : "返回卡牌库";
        var list = GetNode<HFlowContainer>("%ShapeList");
        Clear(list);
        if (shapes == null) return;

        foreach (var shape in shapes.OrderBy(shape => shape.Cells?.Count ?? int.MaxValue))
        {
            var definition = new CardDefine { ID = shape.ID, SizeShape = shape.ID };
            List<BackpackCell> cells;
            List<BackpackCell> expansion;
            try { cells = definition.GetShape(_ => shape, out expansion); }
            catch (InvalidOperationException) { continue; }

            var tile = new Button
            {
                CustomMinimumSize = new Vector2(118, 96),
                MouseDefaultCursorShape = CursorShape.Drag,
                TooltipText = shape.ID
            };
            // 形状在条目上与拖拽时使用同一轮廓，浅色格是扩展格。
            var thumbnail = ShapeThumbnail(cells, expansion, out var origin, out float step);
            tile.AddChild(thumbnail);
            var caption = new Label
            {
                Text = $"{DefinitionName(shape)} · {cells.Count} 格",
                Position = new Vector2(4, 66),
                Size = new Vector2(110, 24),
                MouseFilter = MouseFilterEnum.Ignore,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
            };
            caption.AddThemeColorOverride("font_color", new Color("FFF2D0"));
            caption.AddThemeFontSizeOverride("font_size", 15);
            tile.AddChild(caption);
            var all = cells.Concat(expansion).ToArray();
            int left = all.Min(cell => cell.X), top = all.Min(cell => cell.Y);
            tile.SetDragForwarding(Callable.From<Vector2, Variant>(point =>
            {
                var grab = new BackpackCell(left + Mathf.FloorToInt((point.X - origin.X) / step),
                    top + Mathf.FloorToInt((point.Y - origin.Y) / step));
                return BackpackDragPreview.Start(tile, new() { ["kind"] = "shape", ["id"] = shape.ID },
                    cells, expansion, BackpackRotation.None, cells.Contains(grab) ? grab : null);
            }), default, default);
            list.AddChild(tile);
        }
        if (list.GetChildCount() == 0) FlowText(list, "当前数据目录没有可用形状。", 16);
    }

    private static Control ShapeThumbnail(IReadOnlyList<BackpackCell> cells, IReadOnlyList<BackpackCell> expansion,
        out Vector2 thumbnailOrigin, out float thumbnailStep)
    {
        var thumbnail = new Control { Size = new Vector2(118, 66), MouseFilter = MouseFilterEnum.Ignore };
        var all = cells.Concat(expansion).ToArray();
        int left = all.Min(cell => cell.X), top = all.Min(cell => cell.Y);
        int width = all.Max(cell => cell.X) - left + 1, height = all.Max(cell => cell.Y) - top + 1;
        float step = Math.Min(18, Math.Min(100f / width, 52f / height));
        var origin = (thumbnail.Size - new Vector2(width * step, height * step)) / 2;
        thumbnailOrigin = origin;
        thumbnailStep = step;
        thumbnail.Draw += () =>
        {
            foreach (var cell in all)
            {
                var box = new Rect2(origin + new Vector2(cell.X - left, cell.Y - top) * step, new Vector2(step, step)).Grow(-1);
                thumbnail.DrawRect(box, new Color(cells.Contains(cell) ? "80A993" : "B8CAB06B"));
                thumbnail.DrawRect(box, new Color("3D6554"), false);
            }
        };
        return thumbnail;
    }
}
