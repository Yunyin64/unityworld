using Godot;

namespace Xianxia.Client.UI;

/// <summary>地图底色、战斗压暗和奖励遮罩需要可变的 ColorRect。初始颜色来自本代配色。</summary>
[Tool]
public partial class UiFill : ColorRect
{
    /// <summary>用途标识。运行时可继续按真实地形或演出进度改变颜色。</summary>
    [Export] public string ColorRole { get; set; } = "";

    /// <summary>在使用者读取初始透明度之前完成绑定，编辑器预览也使用同一份数据。</summary>
    public override void _Ready()
    {
        if (ColorRole.Length > 0) Color = UiPalette.Get(ColorRole);
    }
}
