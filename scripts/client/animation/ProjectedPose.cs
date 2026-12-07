using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using File = System.IO.File;

namespace Xianxia.Client.MotionEditing;

internal readonly record struct PartPose(Vector2 Position, float Angle, Vector2 Scale)
{
    internal PartPose Interpolate(PartPose next, float alpha) =>
        new(Position.Lerp(next.Position, alpha), Mathf.LerpAngle(Angle, next.Angle, alpha), Scale.Lerp(next.Scale, alpha));
}

/// <summary>一个独立预览角色及其按关节放置的图层。</summary>
internal sealed class MotionCharacter
{
    private sealed record PartSpec(string Name, string Joint, string? Aim, string Image, float[] Origin, int Depth,
        string? Standard, float AimRest);
    private sealed record StandardPart(string Id, string Part, string Side, string Image, int[] Size,
        Dictionary<string, float[]> Anchors);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    internal sealed record Part(string Name, int Joint, int Aim, float AimRest, float Length, Vector2 Origin,
        byte[] Png, Texture2D Texture);
    internal readonly Part[] Parts;

    internal MotionCharacter(string folder, IReadOnlyDictionary<string, string> overrides)
    {
        string manifest = Path.Combine(folder, "character.json");
        var entries = JsonSerializer.Deserialize<PartSpec[]>(File.ReadAllText(manifest), Json)
            ?? throw new InvalidDataException($"角色装配为空：{manifest}");
        Parts = entries.OrderBy(spec => spec.Depth).Select(spec =>
        {
            string imagePath = Path.Combine(folder, spec.Image);
            var origin = new Vector2(spec.Origin[0], spec.Origin[1]);
            float length = 0;
            if (spec.Standard != null)
            {
                string description = overrides.GetValueOrDefault(spec.Name) ?? Path.Combine(folder, spec.Standard);
                var standard = ReadStandard(description);
                var (start, end) = standard.Part.ToLowerInvariant() switch
                {
                    "upperarm" => ("shoulder", "elbow"),
                    "forearm" => ("elbow", "wrist"),
                    "thigh" => ("hip", "knee"),
                    "shin" => ("knee", "ankle"),
                    _ => throw new InvalidDataException($"未知的标准件部位：{description}")
                };
                if (!standard.Anchors.TryGetValue(start, out var first) || !standard.Anchors.TryGetValue(end, out var second) ||
                    first.Length != 2 || second.Length != 2 || first.Concat(second).Any(value => !float.IsFinite(value)) ||
                    Math.Abs(second[1] - first[1]) > 0.001f || second[0] <= first[0])
                    throw new InvalidDataException($"标准件需要水平有序的 {start}/{end}：{description}");
                origin = new(first[0], first[1]);
                length = second[0] - first[0];
                string parent = Path.GetDirectoryName(description)!;
                imagePath = Path.GetFullPath(Path.Combine(parent, standard.Image));
                if (Path.IsPathRooted(standard.Image) || !imagePath.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"标准件图片需位于描述文件目录内：{description}");
                var part = Load(spec, origin, length, imagePath);
                if (standard.Size.Length != 2 || part.Texture.GetWidth() != standard.Size[0] || part.Texture.GetHeight() != standard.Size[1])
                    throw new InvalidDataException($"图片与标准件 size 不一致：{description}");
                return part;
            }
            return Load(spec, origin, length, imagePath);
        }).ToArray();
    }

    internal static string SlotOf(string description)
    {
        var standard = ReadStandard(description);
        string group = standard.Part.ToLowerInvariant() switch
        {
            "upperarm" => "arm", "forearm" => "elbow", "thigh" => "pants", "shin" => "shin",
            _ => throw new InvalidDataException($"未知的标准件部位：{description}")
        };
        return group + (standard.Side.ToLowerInvariant() switch
        {
            "left" => "Front", "right" => "Back",
            _ => throw new InvalidDataException($"未知的标准件侧别：{description}")
        });
    }

    private static StandardPart ReadStandard(string path) =>
        JsonSerializer.Deserialize<StandardPart>(File.ReadAllText(path), Json)
        is { Part.Length: > 0, Side.Length: > 0, Image.Length: > 0, Size: not null, Anchors: not null } standard
        ? standard : throw new InvalidDataException($"标准件描述缺少部位、侧别、图片、尺寸或锚点：{path}");

    private static Part Load(PartSpec spec, Vector2 origin, float length, string imagePath)
    {
        byte[] png = File.ReadAllBytes(imagePath);
        using var image = new Image();
        if (image.LoadPngFromBuffer(png) != Error.Ok) throw new InvalidDataException($"无法读取部件 PNG：{imagePath}");
        return new(spec.Name, Array.IndexOf(FbxMotionSource.JointNames, spec.Joint),
            Array.IndexOf(FbxMotionSource.JointNames, spec.Aim), spec.AimRest, length, origin, png, ImageTexture.CreateFromImage(image));
    }
}

/// <summary>把相机视图中的关节点映射到固定画幅，并保持肢段横向厚度。</summary>
internal static class ProjectedPose
{
    internal static readonly Vector2I FrameSize = new(640, 480);

    internal static Vector2[] Project(Camera3D camera, Transform3D[] joints) =>
        joints.Select(joint => camera.UnprojectPosition(joint.Origin)).ToArray();

    internal static PartPose Place(MotionCharacter.Part part, Vector2[] points, float scale, float angle)
    {
        var at = points[part.Joint];
        if (part.Aim < 0) return new(at, 0, new(scale, scale));
        var axis = points[part.Aim] - at;
        return part.Length > 0
            ? new(at, angle, new(axis.Length() / part.Length, scale))
            : new(at, angle - part.AimRest, new(scale, scale));
    }
}
