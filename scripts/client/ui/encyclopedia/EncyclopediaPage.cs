using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Entry = Xianxia.Client.UI.EncyclopediaCatalog.Entry;

namespace Xianxia.Client.UI;

/// <summary>百科右页。正文和例子中的相关词均可跳转，也保留供键盘选择的词条按钮。</summary>
public partial class EncyclopediaPage : PanelContainer
{
    internal event Action<string>? Follow;
    internal event Action? ToggleFavorite;

    private ScrollContainer scroll = null!;
    private Button favorite = null!;
    private RichTextLabel answer = null!;
    private RichTextLabel example = null!;
    private GridContainer facts = null!;
    private HFlowContainer links = null!;
    private Button link = null!;

    internal int Offset => scroll.ScrollVertical;

    /// <summary>接入本页的收藏及页内链接。</summary>
    public override void _Ready()
    {
        scroll = GetNode<ScrollContainer>("%Scroll");
        favorite = GetNode<Button>("%Favorite");
        answer = GetNode<RichTextLabel>("%Answer");
        example = GetNode<RichTextLabel>("%Example");
        facts = GetNode<GridContainer>("%Facts");
        links = GetNode<HFlowContainer>("%Links");
        link = GetNode<Button>("%Link");
        scroll.Resized += FitText;
        favorite.Pressed += () => ToggleFavorite?.Invoke();
        answer.MetaClicked += target => Follow?.Invoke(target.AsString());
        example.MetaClicked += target => Follow?.Invoke(target.AsString());
    }

    internal void Bind(Entry? entry, bool saved, IReadOnlyDictionary<string, Entry> catalog)
    {
        var icon = GetNode<TextureRect>("%Icon");
        icon.Texture = entry?.Icon is { } image ? GameBootstrap.Assets.UiImage(image) : null;
        icon.Visible = icon.Texture != null;
        GetNode<Label>("%Chapter").Text = entry == null ? "修行百科" : $"{entry.Chapter}　·　{entry.Number:00}";
        GetNode<Label>("%Term").Text = entry?.Name ?? "从这里读起";
        GetNode<Label>("%Summary").Text = entry?.Summary ?? "点选下方词条直接阅读，或回到目录更换分类和搜索词。";
        GetNode<Label>("%Question").Text = entry?.Question ?? "装好功法以后，灵元怎么变成一次出招？";
        favorite.Visible = entry != null;
        SetFavorite(saved);
        GetNode<EncyclopediaScanGuide>("%ScanGuide").ShowFor(entry?.Name);

        string[] related = entry?.Related ?? ["紫府", "主功法", "灵元", "蓄灵", "扫描", "拼点"];
        var terms = new Regex(string.Join("|", related.OrderByDescending(name => name.Length).Select(Regex.Escape)));
        ShowText(answer, entry?.Answer ?? "在紫府放入主功法，空格中的灵元就能在扫描时分给卡牌。主动攻击牌蓄灵完毕后，扫到末格才有机会发动拼点。", terms, catalog);
        GetNode<Control>("%ExampleBox").Visible = entry != null;
        if (entry != null) ShowText(example, entry.Example, terms, catalog);
        Clear(facts);
        facts.Visible = entry?.Facts is { Count: > 0 };
        if (entry?.Facts != null)
        {
            foreach (var (key, value) in entry.Facts)
            {
                facts.AddChild(new Label
                {
                    Text = key, ThemeTypeVariation = "EmphasisReading", SizeFlagsVertical = SizeFlags.ShrinkBegin
                });
                facts.AddChild(new Label
                {
                    Text = value, ThemeTypeVariation = "TextReading", SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                });
            }
        }

        Clear(links, link);
        GetNode<Label>("%RelatedTitle").Text = entry == null ? "常用词条" : "相关词条";
        foreach (string target in related)
        {
            var button = (Button)link.Duplicate();
            button.UniqueNameInOwner = false;
            button.Text = target;
            button.TooltipText = catalog[target].Summary;
            button.Pressed += () => Follow?.Invoke(target);
            links.AddChild(button);
            button.Show();
        }
        FitText();
        scroll.ScrollVertical = 0;
    }

    // 给自动换行的正文留出滚动条和九宫格内边距。不能用文章当前宽度，否则长文会撑住缩小的窗口。
    private void FitText()
    {
        if (scroll.Size.X <= 0) return;
        static float Margins(Control box) => box.GetThemeConstant("margin_left") + box.GetThemeConstant("margin_right");
        static Vector2 Width(float value) => new(Math.Max(1, value), -1);
        float available = scroll.Size.X - scroll.GetVScrollBar().GetCombinedMinimumSize().X
            - scroll.GetThemeStylebox("panel").GetMinimumSize().X - Margins(GetNode<Control>("%Padding"));
        var icon = GetNode<Control>("%Icon");
        int spacing = GetNode<Control>("%Heading").GetThemeConstant("separation");
        GetNode<Label>("%Term").CustomMaximumSize = Width(available
            - (favorite.Visible ? favorite.GetCombinedMinimumSize().X + spacing : 0)
            - (icon.Visible ? icon.GetCombinedMinimumSize().X + spacing : 0));
        GetNode<Label>("%Summary").CustomMaximumSize = Width(available);
        GetNode<Label>("%Question").CustomMaximumSize = Width(available);
        answer.CustomMaximumSize = Width(available);
        example.CustomMaximumSize = Width(available - GetNode<Control>("%ExampleBox").GetThemeStylebox("panel").GetMinimumSize().X
            - Margins(GetNode<Control>("%Inset")));
        float keyWidth = 0;
        for (int i = 0; i < facts.GetChildCount(); i += 2)
            keyWidth = Math.Max(keyWidth, facts.GetChild<Label>(i).GetCombinedMinimumSize().X);
        for (int i = 1; i < facts.GetChildCount(); i += 2)
            facts.GetChild<Label>(i).CustomMaximumSize = Width(available - keyWidth - facts.GetThemeConstant("h_separation"));
    }

    // 只对词库登记的关联词建立链接，正文按普通文字写入，不解析 BBCode。
    private static void ShowText(RichTextLabel label, string text, Regex terms, IReadOnlyDictionary<string, Entry> catalog)
    {
        label.Clear();
        label.PushFontSize(UiPalette.FontSize("value"));
        label.PushColor(UiPalette.Get("text.primary"));
        int start = 0;
        foreach (Match match in terms.Matches(text))
        {
            label.AddText(text[start..match.Index]);
            label.PushColor(UiPalette.Get("status.success"));
            label.PushMeta(match.Value, RichTextLabel.MetaUnderline.Always, catalog[match.Value].Summary);
            label.AddText(match.Value);
            label.Pop();
            label.Pop();
            start = match.Index + match.Length;
        }
        label.AddText(text[start..]);
        label.Pop();
        label.Pop();
    }

    internal void SetFavorite(bool saved)
    {
        favorite.SetPressedNoSignal(saved);
        favorite.Text = saved ? "已收藏" : "收藏";
        favorite.TooltipText = saved ? "取消收藏" : "加入我的收藏";
    }

    internal void RestoreOffset(int offset) => scroll.ScrollVertical = offset;

    internal void FocusText() => scroll.GrabFocus();

    private static void Clear(Container parent, Node? keep = null)
    {
        foreach (Node child in parent.GetChildren())
        {
            if (child == keep) continue;
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
