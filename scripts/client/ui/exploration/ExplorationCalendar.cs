using Godot;
using UnityWorld.Game.World;

namespace Xianxia.Client.UI.Exploration;

/// <summary>日期和月相由游戏提供，面板及月相图案由当前美术包提供。节日的 MoonPhase 为空，牌上仅显示核心日期。</summary>
[Tool]
public partial class ExplorationCalendar : Panel
{
    public MoonPhase? Moon { get; set; }

    public override void _Draw()
    {
        if (Engine.IsEditorHint() || Moon is not MoonPhase phase) return;
        var date = GetNode<Label>("%WorldDate");
        var font = date.GetThemeFont("font");
        var textWidth = font.GetStringSize(date.Text, fontSize: date.GetThemeFontSize("font_size")).X;
        var center = new Vector2(Mathf.Max(18, date.Position.X + (date.Size.X - textWidth) / 2 - 15), Size.Y / 2);
        var image = GameBootstrap.Assets.UiImage($"calendar.{phase}");
        var size = Vector2.One * 24;
        DrawTextureRect(image, new Rect2(center - size / 2, size), false);
    }
}
