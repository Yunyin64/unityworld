using System;
using System.Linq;
using Godot;
using Xianxia.Client.Battle;
using Xianxia.Client.UI.Templates;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

/// <summary>一名候选人占据一个站位。人物、选中光圈和名签共用点击区域。</summary>
internal partial class RecruitmentSlot : Button
{
    private readonly TemplateSpinePreview actor = new();
    private readonly Label identity = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Label mark = new() { Text = "留意", Visible = false };
    private readonly Label specialty = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly HBoxContainer temperament = new() { Alignment = BoxContainer.AlignmentMode.Center };
    private readonly HFlowContainer traits = new() { Alignment = FlowContainer.AlignmentMode.Center };
    private StyleBoxTexture separator = null!;
    private StyleBoxTexture highlight = null!;
    private bool selected, twoRows;
    private int rarity;
    private float platform;

    internal void Setup(Font titleFace)
    {
        Flat = true;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        // 每个站位的选中和悬停状态独立，调色不能影响同排其他候选人。
        separator = (StyleBoxTexture)GameBootstrap.Assets.UiStyle("recruitment_separator").Duplicate();
        highlight = (StyleBoxTexture)GameBootstrap.Assets.UiStyle("recruitment_highlight").Duplicate();
        foreach (Control child in new Control[] { actor, identity, specialty, temperament, traits, mark })
        {
            child.MouseFilter = MouseFilterEnum.Ignore;
            AddChild(child);
        }
        identity.AddThemeFontOverride("font", titleFace);
        mark.AddThemeColorOverride("font_color", UiPalette.Get("text.gold"));
        mark.AddThemeFontSizeOverride("font_size", UiPalette.FontSize("small"));
        specialty.AddThemeColorOverride("font_color", UiPalette.Get("text.gold"));
        traits.AddThemeConstantOverride("h_separation", 8);
        traits.AddThemeConstantOverride("v_separation", 3);
        Resized += Arrange;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    internal void Mark(bool keep) => mark.Visible = keep;

    internal void Bind(TalentCandidate? person, Npc? actorInWorld, bool compact)
    {
        Visible = person != null;
        twoRows = compact;
        if (person == null)
        {
            Disabled = true;
            actor.SetLook(null);
            TooltipText = "";
            return;
        }
        Modulate = Colors.White;
        Disabled = false;
        actor.SetLook(BattleActorLook.FromData(actorInWorld?.AppearanceData ?? person.Appearance));
        rarity = person.Traits.Max(Recruitment.Rarity);
        identity.Text = $"{person.Name}  ·  {Recruitment.Sex(person.Gender)}";
        specialty.Text = Recruitment.Signature(person);
        // 性格独占第一行。其余词条整项换行，避免汉字在签尾断开。
        foreach (var row in new Container[] { temperament, traits })
        {
            foreach (Node child in row.GetChildren())
            {
                row.RemoveChild(child);
                child.QueueFree();
            }
        }
        var gifts = person.Traits.Skip(1).OrderByDescending(Recruitment.Rarity);
        int index = 0;
        foreach (var trait in gifts.Prepend(person.Traits[0]))
        {
            Container row = index == 0 ? temperament : traits;
            var word = new Label { Name = $"SlotTrait{index++}", Text = trait.DisplayName };
            word.AddThemeFontOverride("font", identity.GetThemeFont("font"));
            row.AddChild(word);
            Recruitment.StyleTrait(word, trait, true, person, actorInWorld);
        }
        Arrange();
    }

    internal void Highlight(bool active)
    {
        selected = active;
        identity.AddThemeColorOverride("font_color", active ? UiPalette.Get("text.gold") : UiPalette.Get("text.onSurface"));
        QueueRedraw();
    }

    private void Arrange()
    {
        if (Size.X <= 0 || Size.Y <= 0) return;
        float footer = twoRows ? Mathf.Clamp(Size.Y * .39f, 125, 180) : Mathf.Clamp(Size.Y * .27f, 164, 221);
        platform = Size.Y - footer;
        float width = Size.X;
        float portraitHeight = platform * 1.05f;
        actor.Size = new Vector2(width * 1.34f, portraitHeight);
        actor.Position = new Vector2(-width * .17f, platform - portraitHeight * .91f - 12);
        int nameSize = twoRows ? Mathf.Clamp((int)(Size.Y / 16), UiPalette.FontSize("reading"), UiPalette.FontSize("heading")) : Mathf.Clamp((int)(width / 11), UiPalette.FontSize("subtitle"), UiPalette.FontSize("award"));
        int textSize = twoRows ? Mathf.Clamp((int)(Size.Y / 23), UiPalette.FontSize("small"), UiPalette.FontSize("reading")) : Mathf.Clamp((int)(width / 16), UiPalette.FontSize("caption"), UiPalette.FontSize("value"));
        identity.AddThemeFontSizeOverride("font_size", nameSize);
        specialty.AddThemeFontSizeOverride("font_size", textSize);
        foreach (var word in temperament.GetChildren().Concat(traits.GetChildren()).OfType<Label>())
            word.AddThemeFontSizeOverride("font_size", textSize);
        identity.Position = new Vector2(0, platform + (twoRows ? 7 : 16));
        identity.Size = new Vector2(width, nameSize + 6);
        mark.Position = new Vector2(width - 42, platform - 22);
        specialty.Position = new Vector2(0, identity.GetRect().End.Y + (twoRows ? 2 : 9));
        specialty.Size = new Vector2(width, textSize + 7);
        specialty.ClipText = true;
        temperament.Position = new Vector2(7, specialty.GetRect().End.Y + (twoRows ? 3 : 8));
        temperament.Size = new Vector2(width - 14, temperament.GetCombinedMinimumSize().Y);
        traits.Position = new Vector2(7, temperament.GetRect().End.Y + (twoRows ? 4 : 9));
        traits.Size = new Vector2(width - 14, Size.Y - traits.Position.Y);
        QueueRedraw();
    }

    /// <summary>圆阵以人物脚下为中心，罕见禀赋显示对应颜色的薄晕。</summary>
    public override void _Draw()
    {
        if (Disabled || platform <= 0) return;
        float cx = Size.X * .5f;
        var gold = UiPalette.Get("status.selection");
        var tint = rarity >= 4 ? new Color(Recruitment.LightInks[rarity]) : gold;
        if (twoRows)
            DrawStyleBox(GameBootstrap.Assets.UiStyle("recruitment_stage"), new Rect2(0, 0, Size.X, platform + 2));
        DrawStyleBox(GameBootstrap.Assets.UiStyle("recruitment_footer"), new Rect2(0, platform + 2, Size.X, Size.Y - platform - 2));
        if (selected || IsHovered() || rarity >= 4)
        {
            var ground = new Vector2(cx, platform - 12);
            float extent = Mathf.Min(cx * .79f, platform * .35f);
            var size = new Vector2(extent * 2, extent * .32f);
            DrawTextureRect(GameBootstrap.Assets.UiImage("recruitment.target"),
                new Rect2(ground - size / 2, size), false, new Color(tint, .8f));
        }
        var line = new Color(selected ? gold : UiPalette.Get("recruit.divider"), selected ? .98f : .40f);
        float y = platform + 3;
        separator.ModulateColor = line;
        DrawStyleBox(separator, new Rect2(10, y - 1, cx - 21, 2));
        DrawStyleBox(separator, new Rect2(cx + 11, y - 1, cx - 21, 2));
        var markSize = Vector2.One * (selected ? 14 : 8);
        DrawTextureRect(GameBootstrap.Assets.UiImage("recruitment.divider"),
            new Rect2(new Vector2(cx, y) - markSize / 2, markSize), false, line);
        if (selected || IsHovered())
        {
            highlight.ModulateColor = new Color(UiPalette.Get("recruit.highlight"), selected ? .16f : .09f);
            DrawStyleBox(highlight, new Rect2(10, y + 3, Size.X - 20, Size.Y - y - 3));
            DrawStyleBox(separator, new Rect2(10, Size.Y - 2, Size.X - 20, 2));
        }
    }
}
