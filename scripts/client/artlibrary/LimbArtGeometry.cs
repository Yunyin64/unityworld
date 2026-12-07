using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Xianxia.Client.ArtLibrary;

internal sealed record ArtTemplate(string Id, string Part, int[] Size, float[] Start, float[] End)
{
    internal void Validate()
    {
        ArtPackageStore.CheckId(Id);
        LimbArtGeometry.Joints(Part);
        if (Size.Length != 2) throw new InvalidDataException($"模板 {Id} 缺少画布尺寸。");
        ArtPackageStore.CheckSize(Size[0], Size[1]);
        foreach (var point in new[] { Start, End })
            if (point.Length != 2 || point.Any(v => !float.IsFinite(v)) || point[0] < 0 || point[0] >= Size[0] ||
                point[1] < 0 || point[1] >= Size[1]) throw new InvalidDataException($"模板 {Id} 的标准点超出画布。");
        if (Start[1] != End[1] || Start[0] >= End[0])
            throw new InvalidDataException($"模板 {Id} 的标准点必须等高，远端在右。");
    }
}

/// <summary>输入、标准件和目标点一律使用 PNG 左上角坐标。导出等比，试摆仅沿轴伸缩。</summary>
internal static class LimbArtGeometry
{
    internal static readonly Dictionary<string, string> Parts = new()
    {
        ["upperArm"] = "上臂", ["forearm"] = "前臂", ["thigh"] = "大腿", ["shin"] = "小腿"
    };

    internal static (string Start, string End, string FirstLabel, string LastLabel) Joints(string? part) => part switch
    {
        "upperArm" => ("shoulder", "elbow", "肩", "肘"),
        "forearm" => ("elbow", "wrist", "肘", "腕"),
        "thigh" => ("hip", "knee", "髋", "膝"),
        "shin" => ("knee", "ankle", "膝", "踝"),
        _ => throw new InvalidDataException("请选择部位。")
    };

    internal static Vector2 Point(float[] p) => new(p[0], p[1]);

    internal static Transform2D StandardTransform(ArtDraft draft, ArtTemplate template)
    {
        var keys = Joints(draft.Part);
        if (draft.Side is not ("left" or "right")) throw new InvalidDataException("请选择角色自身的左右侧。");
        Vector2 Read(string key, string label)
        {
            if (draft.Anchors?.TryGetValue(key, out var p) != true || p.Length != 2 || p.Any(v => !float.IsFinite(v)))
                throw new InvalidDataException("请标出" + label + "点。");
            return Point(p);
        }
        var a = Read(keys.Start, keys.FirstLabel);
        var axis = Read(keys.End, keys.LastLabel) - a;
        if (axis.LengthSquared() < 0.000001f) throw new InvalidDataException("原图两点重合，请移开一个关节点。");
        template.Validate();
        if (template.Part != draft.Part) throw new InvalidDataException("模板与目标部位不匹配。");
        float k = (template.End[0] - template.Start[0]) / axis.LengthSquared();
        var transform = new Transform2D(new Vector2(axis.X, -axis.Y) * k, new Vector2(axis.Y, axis.X) * k, Vector2.Zero);
        transform.Origin = Point(template.Start) - transform * a;
        return transform;
    }

    internal static Transform2D Pose(Vector2 start, Vector2 end, Vector2 p, Vector2 q)
    {
        var axis = q - p;
        if (axis.LengthSquared() < .000001f) throw new InvalidDataException("请拉开两个试摆目标点。");
        var direction = axis.Normalized();
        var transform = new Transform2D(axis / (end.X - start.X), new Vector2(-direction.Y, direction.X), Vector2.Zero);
        transform.Origin = p - transform * start;
        return transform;
    }

    internal sealed record Rendered(Image Image, Vector2I Origin, Rect2I Visible, Vector2I Size)
    {
        internal int[] Overflow => Visible.HasArea() ?
            [Math.Max(0, -Visible.Position.X), Math.Max(0, -Visible.Position.Y),
             Math.Max(0, Visible.End.X - Size.X), Math.Max(0, Visible.End.Y - Size.Y)] : [0, 0, 0, 0];

        internal string Message => string.Join("，", Overflow.Select((v, i) => v == 0 ? "" : new[] { "左", "上", "右", "下" }[i] + "侧超出 " + v + " px").Where(s => s.Length > 0));

        internal byte[] Png()
        {
            if (Message.Length > 0) throw new InvalidDataException(Message);
            using var output = Godot.Image.CreateEmpty(Size.X, Size.Y, false, Godot.Image.Format.Rgba8);
            var area = new Rect2I(Origin, Image.GetSize()).Intersection(new Rect2I(Vector2I.Zero, Size));
            if (area.HasArea()) output.BlitRect(Image, new Rect2I(area.Position - Origin, area.Size), area.Position);
            return output.SavePngToBuffer();
        }
    }

    internal static Rendered Render(ArtDraft draft, Image source, ArtTemplate template)
    {
        draft.Validate();
        var forward = StandardTransform(draft, template);
        var inverse = forward.AffineInverse();
        var size = new Vector2I(template.Size[0], template.Size[1]);
        var crop = source.GetUsedRect().Intersection(new Rect2I(draft.Canvas[0], draft.Canvas[1], draft.Canvas[2], draft.Canvas[3]));
        if (!crop.HasArea()) return new(Image.CreateEmpty(1, 1, false, Image.Format.Rgba8), Vector2I.Zero, default, size);
        // 半像素采样足迹也会越过像素边缘。留出足迹后，以实际输出 alpha 计溢出量。
        Rect2 box = forward * ((Rect2)crop).Grow(1);
        var origin = (Vector2I)box.Position.Floor();
        var extent = (Vector2I)box.End.Ceil() - origin;
        ArtPackageStore.CheckSize(extent.X, extent.Y);
        var pixels = source.GetData();
        var output = new byte[extent.X * extent.Y * 4];
        int stride = source.GetWidth();
        for (int y = 0; y < extent.Y; y++)
        for (int x = 0; x < extent.X; x++)
        {
            var sample = inverse * ((Vector2)origin + new Vector2(x + .5f, y + .5f)) - new Vector2(.5f, .5f);
            var corner = (Vector2I)sample.Floor();
            var fraction = sample - (Vector2)corner;
            float r = 0, g = 0, b = 0, a = 0;
            for (int dy = 0; dy <= 1; dy++)
            for (int dx = 0; dx <= 1; dx++)
            {
                var at = corner + new Vector2I(dx, dy);
                if (!crop.HasPoint(at)) continue;
                int i = (at.Y * stride + at.X) * 4;
                float weight = (dx == 0 ? 1 - fraction.X : fraction.X) * (dy == 0 ? 1 - fraction.Y : fraction.Y) * pixels[i + 3];
                a += weight;
                r += weight * pixels[i]; g += weight * pixels[i + 1]; b += weight * pixels[i + 2];
            }
            int dest = (y * extent.X + x) * 4;
            if (a < .5f) continue;
            output[dest] = (byte)Math.Clamp(MathF.Round(r / a), 0, 255);
            output[dest + 1] = (byte)Math.Clamp(MathF.Round(g / a), 0, 255);
            output[dest + 2] = (byte)Math.Clamp(MathF.Round(b / a), 0, 255);
            output[dest + 3] = (byte)Math.Clamp(MathF.Round(a), 0, 255);
        }
        var image = Image.CreateFromData(extent.X, extent.Y, false, Image.Format.Rgba8, output);
        var visible = image.GetUsedRect();
        visible.Position += origin;
        return new(image, origin, visible, size);
    }
}
