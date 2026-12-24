using Godot;
using System;
using System.Globalization;
using System.Linq;
using UnityWorld.Game.Domain;
using static Xianxia.Client.UI.Templates.TemplateEditorWidgets;

namespace Xianxia.Client.UI.Tca;

public partial class TcaEditorView
{
    private void OpenTemplatePicker(Button anchor, int stage, int index)
    {
        var slot = effects!.Template.Effects[stage].Slots[index];
        var candidates = effects.SlotResults[stage][index].TemplateChoices
            .OrderBy(template => template.Name, StringComparer.CurrentCulture).ThenBy(template => template.Id, StringComparer.Ordinal)
            .ToArray();
        var popup = new PopupPanel { Name = "TemplatePicker", Theme = Theme };
        popup.AddThemeStyleboxOverride("panel", GetThemeStylebox("panel", "Panel"));
        anchor.AddChild(popup);
        popup.PopupHide += popup.QueueFree;

        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 6);
        popup.AddChild(body);
        var search = new LineEdit
        {
            Name = "TemplateSearch", PlaceholderText = $"搜索 {slot.Kind} 模板",
            ClearButtonEnabled = true
        };
        body.AddChild(search);
        var results = new ItemList { Name = "TemplateResults", SizeFlagsVertical = SizeFlags.ExpandFill };
        results.AddThemeFontSizeOverride("font_size", UiPalette.FontSize("caption"));
        results.AddThemeConstantOverride("v_separation", 5);
        results.AddThemeColorOverride("font_color", GetThemeColor("font_color", "Label"));
        results.AddThemeColorOverride("font_selected_color", GetThemeColor("font_color", "SelectedButton"));
        results.AddThemeStyleboxOverride("panel", slotStyle);
        var selection = GetThemeStylebox("normal", "SelectedButton");
        results.AddThemeStyleboxOverride("selected", selection);
        results.AddThemeStyleboxOverride("selected_focus", selection);
        body.AddChild(results);
        var empty = FlowText(body, "没有匹配的模板", 15);

        void Filter(string text)
        {
            string query = text.Trim();
            results.Clear();
            int current = -1;
            foreach (var candidate in candidates)
            {
                string name = candidate.Name.Length > 0 ? candidate.Name : candidate.Id;
                if (!name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                    !candidate.Description.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                    candidate.Explain?.Contains(query, StringComparison.OrdinalIgnoreCase) != true &&
                    !candidate.Id.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;

                int item = results.AddItem(name);
                results.SetItemMetadata(item, candidate.Id);
                string tooltip = string.IsNullOrWhiteSpace(candidate.Explain)
                    ? candidate.Description : $"{candidate.Description}\n\n{candidate.Explain}";
                results.SetItemTooltip(item, $"{tooltip}\n{candidate.Id}");
                if (candidate.Id == slot.TemplateId) current = item;
            }
            empty.Visible = results.ItemCount == 0;
            results.Visible = !empty.Visible;
            if (empty.Visible) return;
            results.Select(query.Length == 0 && current >= 0 ? current : 0);
            results.EnsureCurrentIsVisible();
        }

        void Choose(int item)
        {
            if (!popup.Visible || item < 0 || item >= results.ItemCount) return;
            string selected = results.GetItemMetadata(item).AsString();
            popup.Hide();
            if (selected == slot.TemplateId) return;
            Run(() => ReplaceSlot(stage, index, selected));
        }

        search.TextChanged += Filter;
        search.TextSubmitted += _ =>
        {
            if (results.GetSelectedItems() is [int item]) Choose(item);
        };
        search.GuiInput += input =>
        {
            if (input is InputEventKey { Pressed: true, Keycode: Key.Down } && results.ItemCount > 0)
            {
                results.GrabFocus();
                search.AcceptEvent();
            }
        };
        results.ItemClicked += (item, _, mouse) =>
        {
            if (mouse == (long)MouseButton.Left) Choose((int)item);
        };
        results.ItemActivated += item => Choose((int)item);
        Filter("");

        // 用按钮的位置对齐弹框，并给最下方的槽保留向上展开的空间。
        Rect2 viewport = anchor.GetViewportRect();
        Rect2 button = anchor.GetGlobalRect();
        float below = Math.Max(0, viewport.End.Y - button.End.Y - 4);
        float above = Math.Max(0, button.Position.Y - viewport.Position.Y - 4);
        int desiredHeight = 78 + 26 * Math.Clamp(candidates.Length, 2, 8);
        bool openAbove = below < desiredHeight && above > below;
        int width = (int)Math.Min(322, viewport.Size.X);
        int height = (int)Math.Min(desiredHeight, openAbove ? above : below);
        int x = (int)Math.Clamp(button.End.X - width, viewport.Position.X, viewport.End.X - width);
        int y = (int)(openAbove ? button.Position.Y - height - 4 : button.End.Y + 4);
        popup.PopupOnParent(new Rect2I(x, y, width, height));
        search.GrabFocus();
    }
}
