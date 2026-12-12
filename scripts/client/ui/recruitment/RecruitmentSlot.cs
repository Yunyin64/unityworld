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
        foreach (Control child in new Control[] { actor, identity, specialty, temperament, traits, mark })
        {
            child.MouseFilter = MouseFilterEnum.Ignore;
            AddChild(child);
        }
        identity.AddThemeFontOverride("font", titleFace);
        mark.AddThemeColorOverride("font_color", new Color("ffde92"));
        mark.AddThemeFontSizeOverride("font_size", 14);
        specialty.AddThemeColorOverride("font_color", new Color("efdbaf"));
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
        identity.AddThemeColorOverride("font_color", new Color(active ? "ffde92" : "f1ead7"));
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
        int nameSize = twoRows ? Mathf.Clamp((int)(Size.Y / 16), 19, 26) : Mathf.Clamp((int)(width / 11), 23, 34);
        int textSize = twoRows ? Mathf.Clamp((int)(Size.Y / 23), 14, 18) : Mathf.Clamp((int)(width / 16), 15, 20);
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
        var gold = new Color("efce89");
        var tint = rarity >= 4 ? new Color(Recruitment.LightInks[rarity]) : gold;
        if (twoRows)
        {
            DrawRect(new Rect2(0, 0, Size.X, platform + 2), new Color("0c292f", .30f));
            DrawRect(new Rect2(0, platform + 2, Size.X, Size.Y - platform - 2), new Color("0c2425", .90f));
        }
        if (selected || IsHovered() || rarity >= 4)
        {
            var ground = new Vector2(cx, platform - 12);
            float extent = Mathf.Min(cx * .79f, platform * .35f);
            DrawSetTransform(ground, 0, new Vector2(1, .13f));
            for (int i = 0; i < 7; i++)
                DrawCircle(Vector2.Zero, extent * (1 - i * .1f), new Color(tint, .058f));
            DrawArc(Vector2.Zero, extent, 0, Mathf.Tau, 96, new Color(tint, .76f), 4, true);
            DrawArc(Vector2.Zero, extent * .92f, 0, Mathf.Tau, 96, new Color(tint, .59f), 2, true);
            DrawSetTransform(Vector2.Zero);
        }
        var line = new Color(selected ? gold : new Color("afc7b9"), selected ? .98f : .40f);
        float y = platform + 3;
        DrawLine(new Vector2(10, y), new Vector2(cx - 11, y), line, 1, true);
        DrawLine(new Vector2(cx + 11, y), new Vector2(Size.X - 10, y), line, 1, true);
        Vector2 center = new(cx, y);
        float radius = selected ? 7 : 4;
        DrawColoredPolygon([center + Vector2.Up * radius, center + Vector2.Right * radius,
            center + Vector2.Down * radius, center + Vector2.Left * radius], line);
        if (selected || IsHovered())
        {
            DrawRect(new Rect2(10, y + 3, Size.X - 20, Size.Y - y - 3), new Color("739885", selected ? .16f : .09f));
            DrawLine(new Vector2(10, Size.Y - 1), new Vector2(Size.X - 10, Size.Y - 1), line, 1);
        }
    }
}
