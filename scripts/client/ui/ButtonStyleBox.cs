using Godot;

namespace Xianxia.Client.UI;

/// <summary>通用按钮。底板和金属框保持九宫格边宽，角花单独按按钮和文字之间的空白缩放。</summary>
[Tool]
public partial class ButtonStyleBox : StyleBox
{
    /// <summary>当前状态的底板。</summary>
    [Export] public StyleBoxTexture Face { get; set; } = null!;

    /// <summary>金属边框。笔锋与边框一起着色。</summary>
    [Export] public StyleBoxTexture Frame { get; set; } = null!;

    /// <summary>角花图集。上排为框内花纹，下排为笔锋，左右两列分别对应左上和右下。</summary>
    [Export] public StyleBoxTexture Corners { get; set; } = null!;

    private const float Overhang = 2f;
    private static readonly Vector2 CellSize = new(32, 36);

    /// <summary>给笔锋留出绘制范围，不扩大布局和点击区域。</summary>
    public override Rect2 _GetDrawRect(Rect2 rect) => rect.Grow(Overhang);

    /// <summary>同一状态由不同尺寸的按钮共享。每次只计算本次绘制的区域，不改共享资源。</summary>
    public override void _Draw(Rid toCanvasItem, Rect2 rect)
    {
        Face.Draw(toCanvasItem, rect);
        Frame.Draw(toCanvasItem, rect);

        var size = rect.Size;
        var gap = TextClearance(size);
        var texture = Corners.Texture;
        var cell = texture.GetSize() / 2f;
        var tint = Frame.ModulateColor;

        // 星点在原件横向 18.2 像素处。内花按长宽分别压缩，宽按钮最多显示原件尺寸。
        var inset = new Vector2(2.65f, 2.6f);
        float width = Mathf.Min((size.X - 5f) / 155f, (gap.X - inset.X) / 18.2f);
        float height = (size.Y - 5f) / 43f * (.65f + .35f * Mathf.Min(size.X / 140f, 1f));
        if (width > 0 && height > 0)
            DrawPair(0, inset, new Vector2(width, height).Min(1f));

        // 笔锋在金属框上方，原图的锚点距外沿 2 像素。小按钮的外伸量也跟着缩小。
        float x = Mathf.Min(1f, Mathf.Min(size.X / 96f, gap.X / 11f));
        float y = Mathf.Min(1f, size.Y / 40f) * (.68f + .32f * x);
        if (x > 0 && y > 0)
            DrawPair(1, new Vector2(-Overhang * x, -Overhang * y), new Vector2(x, y));

        void DrawPair(int row, Vector2 offset, Vector2 scale)
        {
            var extent = CellSize * scale;
            var room = (gap - offset).Max(0f).Min(extent);
            if (room.X == extent.X || room.Y == extent.Y)
            {
                DrawStrip(Vector2.Zero, extent);
                return;
            }

            // 沿文字外侧的 L 形空白分两段取图。右下使用图集中已经旋转的另一半。
            DrawStrip(Vector2.Zero, new Vector2(extent.X, room.Y));
            DrawStrip(new Vector2(0, room.Y), new Vector2(room.X, extent.Y - room.Y));

            void DrawStrip(Vector2 start, Vector2 length)
            {
                if (length.X <= 0 || length.Y <= 0) return;
                var region = length * cell / extent;
                var uv = start * cell / extent;
                var origin = new Vector2(0, row * cell.Y);
                texture.DrawRectRegion(toCanvasItem, new Rect2(rect.Position + offset + start, length),
                    new Rect2(origin + uv, region), tint);
                texture.DrawRectRegion(toCanvasItem, new Rect2(rect.End - offset - start - length, length),
                    new Rect2(origin + new Vector2(2 * cell.X, cell.Y) - uv - region, region), tint);
            }
        }
    }

    private Vector2 TextClearance(Vector2 size)
    {
        // 页签共用一个 TabBar，横向只能用单个页签的内边距，不能拿整条栏的宽度估算。
        var gap = new Vector2(ContentMarginLeft, ContentMarginTop);
        var owner = GetCurrentItemDrawn();
        if (owner is TabBar tabs)
            gap.Y = (size.Y - tabs.GetThemeFontSize("font_size")) / 2f;
        else if (owner is Button button && button is not OptionButton &&
            button.Alignment == HorizontalAlignment.Center && button.Icon == null &&
            button.AutowrapMode == TextServer.AutowrapMode.Off)
        {
            string text = button.Text;
            if (text.Length > 0 && !text.Contains('\n'))
            {
                int fontSize = button.GetThemeFontSize("font_size");
                float width = button.GetThemeFont("font").GetStringSize(text, fontSize: fontSize).X;
                gap = (size - new Vector2(width, fontSize)) / 2f;
                if (button.ClipText) gap.X = Mathf.Max(gap.X, ContentMarginLeft);
            }
        }
        return (gap - Vector2.One * 2f).Max(0f);
    }
}
