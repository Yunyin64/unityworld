using Godot;
using Spine;
using Xianxia.Client.MotionEditing;

namespace Xianxia.Client.UI;

/// <summary>制作和回看都使用固定逻辑画幅，窗口缩放仅影响显示。</summary>
public partial class AnimationPreview : Panel
{
    internal MotionCharacter? Character;
    internal PartPose[]? Pose;
    internal Skeleton? Result;
    private readonly float[] vertices = new float[8];
    private static readonly Color[] White = [Colors.White];
    private readonly Vector2[] quad = new Vector2[4];
    private readonly Vector2[] uv = new Vector2[4];

    /// <summary>绘制角色、逻辑画幅和可辨认的地面参考。</summary>
    public override void _Draw()
    {
        var reference = (Vector2)ProjectedPose.FrameSize;
        float scale = Mathf.Min(Size.X / reference.X, Size.Y / reference.Y);
        if (scale <= 0) return;
        var offset = (Size - reference * scale) * 0.5f;
        DrawSetTransform(offset, 0, Vector2.One * scale);
        DrawStyleBox(GameBootstrap.Assets.UiStyle("fill_surface_canvas"), new Rect2(Vector2.Zero, reference));
        DrawLine(new(40, 408), new(600, 408), UiPalette.Get("surface.edge"), 1);
        DrawLine(new(320, 401), new(320, 415), UiPalette.Get("surface.edge"), 1);
        if (Result != null)
        {
            foreach (var slot in Result.DrawOrder)
            {
                if (slot.Attachment is not RegionAttachment part || part.Region is not AtlasRegion region ||
                    region.page.rendererObject is not Texture2D texture) continue;
                part.ComputeWorldVertices(slot, vertices, 0);
                for (int i = 0; i < 4; i++)
                {
                    quad[i] = new(vertices[i * 2], -vertices[i * 2 + 1]);
                    uv[i] = new(part.UVs[i * 2], part.UVs[i * 2 + 1]);
                }
                DrawPolygon(quad, White, uv, texture);
            }
        }
        else if (Character != null && Pose != null)
        {
            for (int i = 0; i < Pose.Length; i++)
            {
                var transform = Pose[i];
                if (transform.Scale.X <= 0 || transform.Scale.Y <= 0) continue;
                var part = Character.Parts[i];
                DrawSetTransform(offset + transform.Position * scale, transform.Angle, transform.Scale * scale);
                DrawTexture(part.Texture, -part.Origin);
            }
        }
        DrawSetTransform(Vector2.Zero);
    }
}
