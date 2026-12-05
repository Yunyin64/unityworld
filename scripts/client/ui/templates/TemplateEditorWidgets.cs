using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;

namespace Xianxia.Client.UI.Templates;

/// <summary>模板页中按数据生成的列表、详情和诊断控件，共用同一套文字与选中样式。</summary>
internal static class TemplateEditorWidgets
{
    /// <summary>制卡和筛选共用可连续勾选的关键词菜单，选择时直接更新调用方的集合。</summary>
    internal static void BindKeywordMenu(Button button, Func<IReadOnlyList<string>> available,
        ICollection<string> selected, string emptyText, Func<string, KeywordDefine?> definitionFor, Action? changed = null,
        bool requireMain = false)
    {
        button.Alignment = HorizontalAlignment.Left;
        button.ClipText = true;
        button.Icon = button.GetThemeIcon("arrow", "OptionButton");
        button.IconAlignment = HorizontalAlignment.Right;
        SetKeywordMenuText(button, selected, emptyText, definitionFor);

        var popup = new PopupPanel { Name = "KeywordPopup" };
        if (button.GetThemeStylebox("normal", "Button").Duplicate() is StyleBoxFlat background)
        {
            var color = background.BgColor;
            color.A = 1;
            background.BgColor = color;
            popup.AddThemeStyleboxOverride("panel", background);
        }
        button.AddChild(popup);
        var body = new VBoxContainer();
        popup.AddChild(body);
        var clear = new Button { Text = requireMain ? "清空附加词" : "清空勾选", Alignment = HorizontalAlignment.Left };
        body.AddChild(clear);
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        body.AddChild(scroll);
        var choices = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        scroll.AddChild(choices);
        var mainGroup = new ButtonGroup { AllowUnpress = !requireMain };

        bool IsMain(string id) => definitionFor(id)?.IsMain == true;
        bool HasClearableKeywords() => requireMain
            ? selected.Any(id => !IsMain(id))
            : selected.Count > 0;

        void SelectionChanged()
        {
            clear.Disabled = !HasClearableKeywords();
            SetKeywordMenuText(button, selected, emptyText, definitionFor);
            changed?.Invoke();
        }

        clear.Pressed += () =>
        {
            if (requireMain)
            {
                foreach (string id in selected.Where(id => !IsMain(id)).ToArray())
                    selected.Remove(id);
            }
            else selected.Clear();
            foreach (CheckBox item in choices.GetChildren().Cast<CheckBox>())
                if (!requireMain || item.ButtonGroup == null) item.SetPressedNoSignal(false);
            SelectionChanged();
        };
        button.Pressed += () =>
        {
            Clear(choices);
            var ids = available();
            var words = ids.Select(id => (Id: id, Definition: definitionFor(id)));
            foreach (var (id, definition) in words.OrderByDescending(word => word.Definition?.IsMain == true))
            {
                bool isMain = definition?.IsMain == true;
                var choice = new CheckBox
                {
                    Text = KeywordLabel(id, isMain),
                    TooltipText = id + "\n" + definition?.Script,
                    ClipText = true,
                    ButtonGroup = isMain ? mainGroup : null,
                    ButtonPressed = selected.Contains(id)
                };
                choice.Pressed += () =>
                {
                    if (!choice.ButtonPressed) selected.Remove(id);
                    else if (isMain)
                    {
                        // 主词切换只移除旧主词，保留同一张卡的附加词。
                        foreach (string previous in selected.Where(IsMain).ToArray())
                            selected.Remove(previous);
                        if (selected is IList<string> ordered) ordered.Insert(0, id);
                        else selected.Add(id);
                    }
                    else if (!selected.Contains(id)) selected.Add(id);
                    SelectionChanged();
                };
                choices.AddChild(choice);
            }
            clear.Disabled = !HasClearableKeywords();
            scroll.ScrollVertical = 0;
            var viewport = button.GetViewportRect();
            var anchor = button.GetGlobalRect();
            int width = Mathf.RoundToInt(Mathf.Clamp(anchor.Size.X, 180, viewport.Size.X));
            int desiredHeight = Math.Min(396, 48 + ids.Count * 33);
            float below = viewport.End.Y - anchor.End.Y;
            float above = anchor.Position.Y - viewport.Position.Y;
            bool openAbove = below < desiredHeight && above > below;
            int height = Mathf.RoundToInt(Mathf.Min(desiredHeight, openAbove ? above : below));
            int x = Mathf.RoundToInt(Mathf.Min(anchor.Position.X, viewport.End.X - width));
            int y = Mathf.RoundToInt(openAbove ? anchor.Position.Y - height : anchor.End.Y);
            popup.PopupOnParent(new Rect2I(x, y, width, height));
        };
    }

    internal static void SetKeywordMenuText(Button button, ICollection<string> selected, string emptyText,
        Func<string, KeywordDefine?> definitionFor)
    {
        string keywords = KeywordDisplayText(selected, definitionFor, ", ");
        button.Text = selected.Count == 0 ? emptyText : keywords;
        button.TooltipText = selected.Count == 0 ? "" : keywords;
    }

    internal static string KeywordDisplayText(IEnumerable<string> ids, Func<string, KeywordDefine?> definitionFor, string separator) =>
        string.Join(separator, ids.Select(id => (Id: id, IsMain: definitionFor(id)?.IsMain == true))
            .OrderByDescending(word => word.IsMain).Select(word => KeywordLabel(word.Id, word.IsMain)));

    private static string KeywordLabel(string id, bool isMain) => isMain ? "[主] " + id : id;

    internal static Button FlowButton(Control parent, string title, Action action, bool selected = false, int height = 34)
    {
        var button = new Button
        {
            Text = title,
            CustomMinimumSize = new(0, height),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true,
            ThemeTypeVariation = selected ? "SelectedKeyword" : "KeywordButton"
        };
        button.Pressed += action;
        parent.AddChild(button);
        return button;
    }

    internal static Label FlowText(Control parent, string text, int size = 18, bool wrap = true)
    {
        var label = new Label
        {
            Text = text,
            CustomMinimumSize = new(0, 28),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", new Color("33382b"));
        parent.AddChild(label);
        return label;
    }

    internal static void Clear(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    internal static string DefinitionName(DefineBase definition) =>
        string.IsNullOrWhiteSpace(definition.DisplayName) ? definition.ID : definition.DisplayName;
}
