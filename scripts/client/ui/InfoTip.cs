using System.Collections.Generic;
using Godot;

namespace Xianxia.Client.UI;

/// <summary>通用悬浮信息。调用方可以只给标题和正文，也可以补充题签、注解、插图和重点数据。</summary>
public sealed record InfoTipData(string Title, string Description, string Caption = "", string Note = "",
    Color? Accent = null, Texture2D? Art = null)
{
    /// <summary>随可用宽度自动换行的重点数据，每项可指定颜色。</summary>
    public IReadOnlyList<(string Text, Color Tone)> Values { get; init; } = [];
}

/// <summary>通用信息面板，排版与调用方的具体业务无关。</summary>
public partial class InfoTip : PanelContainer
{
    private InfoTipData? current;

    /// <summary>替换提示内容，返回是否需要重新测量。</summary>
    public bool Bind(InfoTipData data)
    {
        if (data == current) return false;
        current = data;
        GetNode<Label>("%Title").Text = data.Title;
        var caption = GetNode<Label>("%Caption");
        caption.Text = data.Caption;
        caption.Visible = data.Caption.Length > 0;
        caption.AddThemeColorOverride("font_color", data.Accent ?? UiPalette.Get("status.selection"));
        var image = GetNode<TextureRect>("%Image");
        image.Texture = data.Art;
        image.Visible = data.Art != null;
        var note = GetNode<Label>("%Note");
        note.Text = data.Note;
        note.Visible = data.Note.Length > 0;
        var body = GetNode<Label>("%Description");
        body.Text = data.Description;
        body.Visible = data.Description.Length > 0;
        body.GetParent<PanelContainer>().Visible = body.Visible;
        body.MaxLinesVisible = -1;
        body.LinesSkipped = 0;
        var values = GetNode<HFlowContainer>("%Values");
        foreach (Node child in values.GetChildren())
        {
            values.RemoveChild(child);
            child.QueueFree();
        }
        foreach (var (text, tone) in data.Values)
        {
            var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
            label.AddThemeColorOverride("font_color", tone);
            label.AddThemeFontSizeOverride("font_size", UiPalette.FontSize("reading"));
            values.AddChild(label);
        }
        values.Visible = data.Values.Count > 0;
        GetNode<Control>("%Divider").Visible = values.Visible || body.Visible;
        return true;
    }
}
