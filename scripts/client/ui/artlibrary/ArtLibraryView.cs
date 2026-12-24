using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xianxia.Client.ArtLibrary;
using Xianxia.Client.UI.Templates;

namespace Xianxia.Client.UI.ArtLibrary;

/// <summary>从首页进入的美术素材工作区。</summary>
public partial class ArtLibraryView : Control
{
    private ArtPackageStore? store;
    private ArtCatalog catalog = null!;
    private ArtCatalog.Entry[] results = [];
    private ArtCatalog.Entry? selected;
    private ArtImageCanvas canvas = null!;
    private VBoxContainer navigation = null!;
    private VBoxContainer properties = null!;
    private HFlowContainer modes = null!;
    private HFlowContainer tiles = null!;
    private ScrollContainer gallery = null!;
    private OptionButton source = null!;
    private OptionButton partFilter = null!;
    private LineEdit search = null!;
    private Label status = null!;
    private FileDialog picker = null!;
    private readonly List<(TextureRect Thumbnail, ArtCatalog.Entry Entry)> loading = new();
    private string category = "全部";
    private string sourceId = "";
    private string partId = "";
    private string side = "";
    private int scrollPosition;
    private string? openedAddress;
    private bool leaveDialogOpen;

    /// <summary>绑定固定场景控件并读取正式图片目录。</summary>
    public override void _Ready()
    {
        canvas = GetNode<ArtImageCanvas>("%Canvas");
        navigation = GetNode<VBoxContainer>("%Navigation");
        properties = GetNode<VBoxContainer>("%Properties");
        modes = GetNode<HFlowContainer>("%Mode");
        tiles = GetNode<HFlowContainer>("%Tiles");
        gallery = GetNode<ScrollContainer>("%Gallery");
        source = GetNode<OptionButton>("%Source");
        partFilter = GetNode<OptionButton>("%PartFilter");
        search = GetNode<LineEdit>("%Search");
        status = GetNode<Label>("%Status");
        try { store = new ArtPackageStore(ClientAssets.AuthorRoot); }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        { status.Text = "作者包不可写：" + error.Message; }

        picker = new FileDialog
        {
            Title = "导入透明 PNG", FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem, Filters = ["*.png ; PNG 图片"]
        };
        AddChild(picker);
        picker.FileSelected += path =>
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                StartDraft(null, bytes, Path.GetFileNameWithoutExtension(path));
            }
            catch (Exception error) { status.Text = error.Message; }
        };
        GetNode<Button>("%Home").Pressed += () => Leave(GameBootstrap.OpenHome);
        GetNode<Button>("%Back").Pressed += () => Leave(BackToLibrary);
        GetNode<Button>("%Import").Pressed += () => picker.PopupCenteredRatio(.8f);
        GetNode<Button>("%Save").Pressed += () => Save(false);
        GetNode<Button>("%Copy").Pressed += () => Save(true);
        search.TextChanged += _ => RefreshGallery();
        source.ItemSelected += index =>
        {
            sourceId = index == 0 ? "" : source.GetItemText((int)index);
            RefreshGallery();
        };
        partFilter.AddItem("全部部位");
        foreach (var part in LimbArtGeometry.Parts)
        {
            partFilter.AddItem("左" + part.Value);
            partFilter.AddItem("右" + part.Value);
        }
        partFilter.ItemSelected += index =>
        {
            partId = index == 0 ? "" : LimbArtGeometry.Parts.Keys.ElementAt(((int)index - 1) / 2);
            side = index == 0 ? "" : index % 2 == 1 ? "left" : "right";
            RefreshGallery();
        };
        canvas.Resized += canvas.Fit;
        canvas.MovePoint = MovePoint;
        canvas.BeginMove = () => dragStart = draft?.Copy();
        canvas.EndMove = FinishPointMove;
        canvas.HistoryUndo = () => RestoreHistory(undo, redo);
        canvas.HistoryRedo = () => RestoreHistory(redo, undo);
        ReloadCatalog();
        Browse();
    }

    private void ReloadCatalog()
    {
        catalog = new ArtCatalog(GameBootstrap.Assets, store);
        source.Clear();
        source.AddItem("全部来源");
        var ids = catalog.Entries.SelectMany(entry => entry.Sources).Select(asset => asset.SourceId)
            .Distinct().Order(StringComparer.Ordinal).ToArray();
        foreach (string id in ids) source.AddItem(id);
        int index = Array.IndexOf(ids, sourceId) + 1;
        source.Select(index);
        if (index == 0) sourceId = "";
    }

    /// <summary>只为当前可见的结果逐帧准备缩略图。</summary>
    public override void _Process(double delta)
    {
        if (!gallery.Visible || loading.Count == 0) return;
        var visible = gallery.GetGlobalRect();
        for (int i = 0, rendered = 0; i < loading.Count && rendered < 5;)
        {
            var (thumbnail, entry) = loading[i];
            if (!visible.Intersects(thumbnail.GetGlobalRect())) { i++; continue; }
            thumbnail.Texture = catalog.Thumbnail(entry);
            loading.RemoveAt(i);
            rendered++;
        }
    }

    /// <summary>归还画布持有的原始图像。</summary>
    public override void _ExitTree() => original?.Dispose();

    private void Browse()
    {
        draft = null;
        original?.Dispose();
        original = null;
        canvas.Texture = null;
        canvas.Visible = false;
        gallery.Visible = true;
        modes.Visible = false;
        search.Show();
        source.Show();
        partFilter.Show();
        GetNode<Label>("%Heading").Text = "素材库";
        foreach (string name in new[] { "Back", "Save", "Copy" }) GetNode<Button>("%" + name).Hide();
        GetNode<Button>("%Import").Show();
        RefreshGallery();
    }

    private void RefreshGallery()
    {
        var query = search.Text.Trim();
        string? address = selected?.Address;
        results = catalog.Entries.Where(e => (category == "全部" || category == e.Category) &&
            (query.Length == 0 || e.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                e.Usage.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                e.Address.Contains(query, StringComparison.OrdinalIgnoreCase)) &&
            (partId.Length == 0 || e.Part == partId && e.Side == side) &&
            (sourceId.Length == 0 || e.Sources.Any(a => a.SourceId == sourceId) && catalog.EffectiveSource(e) == sourceId)).ToArray();
        selected = results.FirstOrDefault(e => e.Address == address) ?? results.FirstOrDefault(e => e.Address == openedAddress);
        loading.Clear();
        Clear(navigation);
        foreach (string item in ArtCatalog.Categories)
        {
            var button = AddButton(navigation, item, () => { category = item; RefreshGallery(); });
            if (item == category) button.ThemeTypeVariation = "SelectedButton";
        }
        Clear(tiles);
        foreach (var entry in results)
        {
            var button = new Button { CustomMinimumSize = new Vector2(142, 120),
                TooltipText = entry.Usage.Length == 0 ? entry.Name : entry.Name + "\n" + entry.Usage, ClipText = true };
            tiles.AddChild(button);
            if (entry == selected) button.ThemeTypeVariation = "SelectedButton";
            var item = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            button.AddChild(item);
            item.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            var thumb = new TextureRect
            {
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore
            };
            item.AddChild(thumb);
            var caption = new Label { Text = entry.Name, HorizontalAlignment = HorizontalAlignment.Center,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = MouseFilterEnum.Ignore };
            caption.AddThemeColorOverride("font_color", UiPalette.Get("text.onSurface"));
            item.AddChild(caption);
            loading.Add((thumb, entry));
            button.Pressed += () =>
            {
                if (selected != entry && results.Contains(selected)) tiles.GetChild<Button>(Array.IndexOf(results, selected)).ThemeTypeVariation = "";
                selected = entry;
                button.ThemeTypeVariation = "SelectedButton";
                ShowDetails();
            };
            button.GuiInput += input =>
            {
                if (input is InputEventMouseButton { DoubleClick: true, Pressed: true, ButtonIndex: MouseButton.Left }) Open(entry);
            };
        }
        ShowDetails();
    }

    private void ShowDetails()
    {
        Clear(properties);
        status.Text = results.Length == 0 ? "没有匹配的素材" : $"{results.Length} 件素材";
        if (selected is not { } entry) return;
        AddLabel(properties, entry.Name);
        using var image = new Image();
        var asset = catalog.Read(entry, image);
        if (asset != null)
        {
            properties.AddChild(new TextureRect
            {
                Texture = ImageTexture.CreateFromImage(image), CustomMinimumSize = new Vector2(0, 176),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
            });
            AddLabel(properties, $"{image.GetWidth()} × {image.GetHeight()}  {Path.GetExtension(entry.Address).TrimStart('.').ToUpperInvariant()}");
        }
        else AddLabel(properties, "图片无法读取");
        AddLabel(properties, $"分类  {entry.Category}");
        if (entry.Usage.Length != 0) AddLabel(properties, $"用途  {entry.Usage}");
        AddLabel(properties, $"当前来源  {asset?.SourceId ?? "无"}");
        AddLabel(properties, entry.Address);
        var skipped = entry.Sources.TakeWhile(candidate => candidate != asset).Select(candidate => candidate.SourceId).ToArray();
        if (skipped.Length != 0) AddLabel(properties, "无法读取  " + string.Join("、", skipped));
        if (entry.Sources.Count > 1 || asset == null)
            AddLabel(properties, "可追溯来源  " + string.Join(" → ", entry.Sources.Select(candidate => candidate.SourceId)));
        AddButton(properties, "打开编辑", () => Open(entry)).Disabled = asset == null;
    }

    private void BackToLibrary()
    {
        ReloadCatalog();
        Browse();
        gallery.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, scrollPosition);
    }

    private void Open(ArtCatalog.Entry entry) => Leave(() =>
    {
        try { StartDraft(entry); }
        catch (Exception error) { status.Text = error.Message; }
    });

    private void Leave(Action next)
    {
        if (leaveDialogOpen) return;
        if (!Dirty) { next(); return; }
        leaveDialogOpen = true;
        var dialog = new ConfirmationDialog { Title = "素材尚未保存", OkButtonText = "保存并继续", CancelButtonText = "取消", DialogHideOnOk = false };
        AddChild(dialog);
        var message = TemplateDialogLayout.AddScrollableText(dialog, $"“{draft!.Name}”有未保存修改。");
        void Close() { leaveDialogOpen = false; dialog.QueueFree(); }
        dialog.Canceled += Close;
        dialog.Confirmed += () =>
        {
            if (Save(false)) { Close(); next(); }
            else TemplateDialogLayout.SetMessage(dialog, message, status.Text);
        };
        dialog.AddButton("放弃修改", false, "discard").Pressed += () =>
        {
            Close();
            draft = null;
            next();
        };
        TemplateDialogLayout.Show(dialog, compactMessage: message);
    }

    private static void Clear(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            node.RemoveChild(child);
            child.QueueFree();
        }
    }

    private static Button AddButton(Node parent, string name, Action action)
    {
        var button = new Button { Text = name, ClipText = parent is VBoxContainer };
        parent.AddChild(button);
        button.Pressed += action;
        return button;
    }

    private static void AddLabel(Node parent, string text) =>
        parent.AddChild(new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart });
}
