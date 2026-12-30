using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Entry = Xianxia.Client.UI.EncyclopediaCatalog.Entry;

namespace Xianxia.Client.UI;

/// <summary>首页百科。浏览记录、目录和收藏都属于阅读器，与角色和存档无关。</summary>
public partial class Encyclopedia : Panel
{
    private const string All = "全部词条";
    private const string Favorites = "我的收藏";
    private const string Recent = "最近阅读";
    private const string SettingsPath = "user://encyclopedia.cfg";

    private sealed record Location(string Section, string Query, string? Term,
        int Offset = 0, double IndexOffset = 0, bool IndexVisible = false);

    internal event Action? Closed;
    private EncyclopediaCatalog catalog = null!;
    private readonly List<string> favorites = [];
    private readonly List<string> recent = [];
    private readonly Stack<Location> back = new();
    private readonly Stack<Location> forward = new();
    private readonly Dictionary<string, Button> chapters = [];
    private Location current = new(All, "", null);
    private Entry[] matches = [];
    private bool typing;
    private bool showingIndex = true;
    private bool singlePane;

    private LineEdit search = null!;
    private OptionButton sectionPicker = null!;
    private ItemList results = null!;
    private EncyclopediaPage page = null!;
    private Button previous = null!;
    private Button next = null!;
    private Button browse = null!;

    /// <summary>只绑定界面。第一次打开百科时才读取词库和个人书签。</summary>
    public override void _Ready()
    {
        search = GetNode<LineEdit>("%Search");
        results = GetNode<ItemList>("%Results");
        sectionPicker = GetNode<OptionButton>("%SectionPicker");
        page = GetNode<EncyclopediaPage>("%Page");
        previous = GetNode<Button>("%Back");
        next = GetNode<Button>("%Forward");
        browse = GetNode<Button>("%Browse");

        search.TextChanged += Filter;
        search.TextSubmitted += _ => ReadFirst();
        sectionPicker.ItemSelected += index => ChooseSection(chapters.Keys.ElementAt((int)index));
        results.ItemSelected += index => Read(matches[(int)index]);
        results.ItemActivated += index =>
        {
            Read(matches[(int)index]);
            page.FocusText();
        };
        previous.Pressed += () => Move(back, forward);
        next.Pressed += () => Move(forward, back);
        browse.Pressed += () =>
        {
            if (showingIndex && current.Term is { } name) Read(catalog.Entries[name]);
            else ShowIndex(true);
        };
        GetNode<Button>("%Reset").Pressed += () => Navigate(new(All, "", null));
        GetNode<Button>("%SearchAll").Pressed += () => Navigate(new(All, current.Query, null));
        GetNode<Button>("%All").Pressed += () => Navigate(new(All, current.Section == All ? "" : current.Query, null));
        GetNode<Button>("%Close").Pressed += Close;
        page.Follow += Follow;
        page.ToggleFavorite += ToggleFavorite;
        Resized += Fit;
    }

    internal void Open()
    {
        Show();
        if (catalog == null)
        {
            catalog = new EncyclopediaCatalog();
            LoadBookmarks();
            CreateChapters();
            Display(current);
        }
        Fit();
        if (singlePane) ShowIndex(true);
        else if (matches.Length == 0) search.GrabFocus();
        else results.GrabFocus();
    }

    private void Close()
    {
        typing = false;
        SaveBookmarks();
        Hide();
        Closed?.Invoke();
    }

    private void CreateChapters()
    {
        GetNode<Label>("%Total").Text = $"  {catalog.Chapters.Count} 卷　共 {catalog.Entries.Count} 条";
        var column = GetNode<VBoxContainer>("%Chapters");
        var template = GetNode<Button>("%ChapterButton");
        foreach (string section in new[] { All, Favorites, Recent }.Concat(catalog.Chapters.Keys))
        {
            var button = (Button)template.Duplicate();
            button.UniqueNameInOwner = false;
            button.Pressed += () => ChooseSection(section);
            column.AddChild(button);
            button.Show();
            chapters.Add(section, button);
            sectionPicker.AddItem(section);
        }
    }

    private IEnumerable<Entry> Contents(string section) => section switch
    {
        All => catalog.Entries.Values,
        Favorites => favorites.Select(name => catalog.Entries[name]),
        Recent => recent.Select(name => catalog.Entries[name]),
        _ => catalog.Chapters[section]
    };

    private void RefreshChapters()
    {
        int index = 0;
        foreach (var (section, button) in chapters)
        {
            button.Text = $"{section}　{Contents(section).Count()}";
            button.SetPressedNoSignal(section == current.Section);
            sectionPicker.SetItemText(index, button.Text);
            if (section == current.Section) sectionPicker.Select(index);
            index++;
        }
    }

    private void ChooseSection(string section)
    {
        if (current.Section == section)
        {
            chapters[section].SetPressedNoSignal(true);
            return;
        }
        Navigate(new(section, current.Query, null));
    }

    private void Filter(string text)
    {
        // 连续输入只产生一次后退记录，逐字预览不占用最近阅读。
        if (!typing) Remember();
        typing = true;
        Display(new(current.Section, text, null));
    }

    private void ReadFirst()
    {
        if (matches.Length == 0) return;
        Read(matches[0]);
        if (!singlePane) results.GrabFocus();
    }

    private void Read(Entry entry)
    {
        if (entry.Name != current.Term)
        {
            Remember();
            current = new(current.Section, current.Query, entry.Name);
            BindPage(entry);
        }
        typing = false;
        MarkRead(entry.Name);
        ShowIndex(false);
    }

    private void Follow(string term)
    {
        // 能在原列表找到就保留筛选。跨卷链接离开筛选，后退可还原原来的查询与阅读位置。
        if (matches.Any(entry => entry.Name == term))
            Navigate(new(current.Section, current.Query, term));
        else
            Navigate(new(catalog.Entries[term].Chapter, "", term));

        MarkRead(term);
        ShowIndex(false);
        if (!singlePane) page.FocusText();
    }

    private void MarkRead(string name)
    {
        recent.Remove(name);
        recent.Insert(0, name);
        if (recent.Count > 20) recent.RemoveAt(recent.Count - 1);
        // 在最近阅读中翻页时保持当前列表次序，重新进入目录再按时间排序。
        RefreshChapters();
    }

    private Location Capture() => current with
    {
        Offset = page.Offset,
        IndexOffset = results.GetVScrollBar().Value,
        IndexVisible = singlePane && showingIndex
    };

    private void Remember()
    {
        back.Push(Capture());
        forward.Clear();
        UpdateArrows();
    }

    private void Navigate(Location location)
    {
        typing = false;
        Remember();
        Display(location);
    }

    private void Move(Stack<Location> from, Stack<Location> to)
    {
        if (!from.TryPop(out var location)) return;
        typing = false;
        to.Push(Capture());
        Display(location, restore: true);
        ShowIndex(location.IndexVisible || current.Term == null);
    }

    private void UpdateArrows()
    {
        previous.Disabled = back.Count == 0;
        next.Disabled = forward.Count == 0;
    }

    private void Display(Location target, bool restore = false)
    {
        if (search.Text != target.Query) search.Text = target.Query;
        matches = EncyclopediaCatalog.Search(Contents(target.Section), target.Query);
        int selected = Math.Max(0, Array.FindIndex(matches, entry => entry.Name == target.Term));
        var entry = matches.Length == 0 ? null : matches[selected];
        current = target with { Term = entry?.Name };
        RefreshChapters();
        UpdateArrows();

        results.Clear();
        foreach (var item in matches)
        {
            int index = results.AddItem(RowText(item));
            results.SetItemTooltip(index, $"{item.Chapter} · {item.Name}\n{item.Summary}");
        }
        GetNode<Label>("%Count").Text = $"{target.Section} · {matches.Length} 条";
        GetNode<Button>("%Reset").Disabled = target.Section == All && target.Query.Length == 0;
        var searchAll = GetNode<Button>("%SearchAll");
        int total = entry != null && target.Section != All && !string.IsNullOrWhiteSpace(target.Query)
            ? EncyclopediaCatalog.Search(catalog.Entries.Values, target.Query).Length : 0;
        searchAll.Visible = total > matches.Length;
        if (searchAll.Visible) searchAll.Text = $"搜索全部卷 · {total} 条";
        results.Visible = entry != null;
        GetNode<Control>("%Empty").Visible = entry == null;
        if (entry == null) ShowEmpty();
        else
        {
            results.Select(selected);
            results.EnsureCurrentIsVisible();
        }
        BindPage(entry);
        if (restore && current.Term == target.Term)
        {
            // 文字换行和列表高度在容器排版后才确定。
            var restored = current;
            Callable.From(() =>
            {
                if (!ReferenceEquals(current, restored)) return;
                page.RestoreOffset(target.Offset);
                results.GetVScrollBar().Value = target.IndexOffset;
            }).CallDeferred();
        }
        browse.Disabled = entry == null;
        if (entry == null) ShowIndex(true);
    }

    private string RowText(Entry entry) => favorites.Contains(entry.Name) ? $"★  {entry.Name}" : entry.Name;

    private void BindPage(Entry? entry) => page.Bind(entry, entry != null && favorites.Contains(entry.Name), catalog.Entries);

    private void ShowEmpty()
    {
        bool filtering = !string.IsNullOrWhiteSpace(current.Query);
        GetNode<Label>("%EmptyTitle").Text = filtering ? "没有找到词条" :
            current.Section == Favorites ? "还没有收藏" : "还没有阅读记录";
        GetNode<Label>("%EmptyHint").Text = filtering ? "试试更短的词，或换个说法。" :
            current.Section == Favorites ? "点词条右上角的「收藏」，下次就能在这里找到它。" : "点开词条后，这里会保留最近读过的 20 条。";
        GetNode<Button>("%All").Text = !filtering ? "浏览全部词条" : current.Section == All ? "清空搜索" : "在全部词条中找";
    }

    private void ToggleFavorite()
    {
        if (current.Term is not { } name) return;
        bool added = !favorites.Remove(name);
        if (added) favorites.Insert(0, name);
        SaveBookmarks();
        if (current.Section == Favorites)
        {
            // 取消收藏后读紧接着的下一条，移除末条时退到上一条。
            int removed = Array.FindIndex(matches, entry => entry.Name == name);
            string? adjacent = matches.Length <= 1 ? null :
                matches[removed == matches.Length - 1 ? removed - 1 : removed + 1].Name;
            Display(current with { Term = adjacent });
            return;
        }
        page.SetFavorite(added);
        RefreshChapters();
        int index = Array.FindIndex(matches, entry => entry.Name == name);
        results.SetItemText(index, RowText(matches[index]));
    }

    private void LoadBookmarks()
    {
        var settings = new ConfigFile();
        if (!FileAccess.FileExists(SettingsPath) || settings.Load(SettingsPath) != Error.Ok) return;
        foreach (var (key, list) in new[] { ("favorites", favorites), ("recent", recent) })
        {
            var stored = settings.GetValue("reader", key, Array.Empty<string>());
            if (stored.VariantType == Variant.Type.PackedStringArray)
                list.AddRange(stored.AsStringArray().Where(catalog.Entries.ContainsKey).Distinct());
        }
    }

    private void SaveBookmarks()
    {
        var settings = new ConfigFile();
        settings.SetValue("reader", "favorites", favorites.ToArray());
        settings.SetValue("reader", "recent", recent.ToArray());
        var error = settings.Save(SettingsPath);
        if (error != Error.Ok) GD.PushWarning($"百科收藏和阅读记录仅在本次打开时有效，保存失败（{error}）。");
    }

    private void Fit()
    {
        var panel = GetNode<Control>("Book");
        var available = UiPalette.FloatingArea(panel, new Rect2(Vector2.Zero, Size)).Size;
        float width = Mathf.Clamp(available.X * 0.5f, 0, 754);
        float height = Mathf.Clamp(available.Y * 0.5f, 0, 438);
        panel.OffsetLeft = -width;
        panel.OffsetRight = width;
        panel.OffsetTop = -height;
        panel.OffsetBottom = height;

        bool collapse = Size.X < 1050;
        singlePane = Size.X < 790;
        GetNode<Control>("%Title").Visible = Size.X >= 570;
        GetNode<Control>("%Total").Visible = !singlePane;
        GetNode<Control>("%Sections").Visible = !collapse;
        GetNode<Control>("%Hints").Visible = !singlePane && Size.Y >= 620;
        sectionPicker.Visible = collapse;
        browse.Visible = singlePane;
        var index = GetNode<Control>("%Index");
        index.SizeFlagsHorizontal = singlePane ? SizeFlags.ExpandFill : SizeFlags.Fill;
        UpdatePanes();
    }

    private void ShowIndex(bool value)
    {
        showingIndex = value;
        UpdatePanes();
        if (!singlePane) return;
        if (value) search.GrabFocus();
        else page.FocusText();
    }

    private void UpdatePanes()
    {
        GetNode<Control>("%Index").Visible = !singlePane || showingIndex;
        page.Visible = !singlePane || !showingIndex;
        browse.Text = showingIndex ? "阅读" : "目录";
    }

    /// <summary>只在阅读器打开时接管查找、历史和退出键。输入法选词时让输入框先处理。</summary>
    public override void _Input(InputEvent input)
    {
        if (!IsVisibleInTree() || input is not InputEventKey { Pressed: true, Echo: false } key || search.HasImeText()) return;
        if (key.Keycode == Key.Escape) Close();
        else if (key.CtrlPressed && key.Keycode == Key.F)
        {
            ShowIndex(true);
            search.GrabFocus();
            search.Edit();
            search.SelectAll();
        }
        else if (key.AltPressed && key.Keycode == Key.Left) Move(back, forward);
        else if (key.AltPressed && key.Keycode == Key.Right) Move(forward, back);
        else return;
        GetViewport().SetInputAsHandled();
    }
}
