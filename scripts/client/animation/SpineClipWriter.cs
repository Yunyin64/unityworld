using Godot;
using Spine;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using File = System.IO.File;

namespace Xianxia.Client.MotionEditing;

/// <summary>保存与读取独立的 Spine 4.2 骨架、图集和动作。</summary>
internal static class SpineClipWriter
{
    internal const string Track = "motion";

    internal static void Write(string folder, MotionCharacter character, double[] times, PartPose[][] frames)
    {
        var bones = new List<object> { new { name = "root" } };
        var slots = new List<object>();
        var attachments = new Dictionary<string, object>();
        var tracks = new Dictionary<string, object>();
        var atlas = new StringBuilder();
        for (int index = 0; index < character.Parts.Length; index++)
        {
            var part = character.Parts[index];
            string file = $"part-{index}.png";
            File.WriteAllBytes(Path.Combine(folder, file), part.Png);
            int w = part.Texture.GetWidth();
            int h = part.Texture.GetHeight();
            if (index > 0) atlas.AppendLine();
            atlas.AppendLine(file).AppendLine($"size: {w},{h}").AppendLine("filter: Linear,Linear")
                .AppendLine("pma: false").AppendLine(part.Name).AppendLine($"bounds: 0,0,{w},{h}");
            bones.Add(new { name = part.Name, parent = "root" });
            slots.Add(new { name = part.Name, bone = part.Name, attachment = part.Name });
            attachments.Add(part.Name, new Dictionary<string, object>
            {
                [part.Name] = new { path = part.Name, x = w / 2f - part.Origin.X, y = part.Origin.Y - h / 2f, width = w, height = h }
            });
            var translate = new object[times.Length];
            var rotate = new object[times.Length];
            var scale = new object[times.Length];
            float angle = frames[0][index].Angle;
            for (int frame = 0; frame < times.Length; frame++)
            {
                PartPose pose = frames[frame][index];
                // Spine 插值在连续角度上进行，避免跨 ±180° 时绕长弧。
                angle += Mathf.AngleDifference(angle, pose.Angle);
                double time = times[frame];
                translate[frame] = new { time, x = pose.Position.X, y = -pose.Position.Y };
                rotate[frame] = new { time, value = -Mathf.RadToDeg(angle) };
                scale[frame] = new { time, x = pose.Scale.X, y = pose.Scale.Y };
            }
            tracks.Add(part.Name, new { translate, rotate, scale });
        }
        var data = new
        {
            skeleton = new { hash = "", spine = "4.2.0", y = -ProjectedPose.FrameSize.Y, width = ProjectedPose.FrameSize.X,
                height = ProjectedPose.FrameSize.Y, images = "./" },
            bones,
            slots,
            skins = new[] { new { name = "default", attachments } },
            animations = new Dictionary<string, object> { [Track] = new { bones = tracks } }
        };
        File.WriteAllBytes(Path.Combine(folder, "skeleton.json"), JsonSerializer.SerializeToUtf8Bytes(data));
        File.WriteAllText(Path.Combine(folder, "skeleton.atlas"), atlas.ToString());
    }

    internal static (Skeleton Skeleton, Spine.Animation Animation) Open(string folder, string track)
    {
        using var atlasText = File.OpenText(Path.Combine(folder, "skeleton.atlas"));
        var atlas = new Atlas(atlasText, folder, new ClipTextureLoader());
        var reader = new SkeletonJson(atlas);
        using var skeletonText = File.OpenText(Path.Combine(folder, "skeleton.json"));
        var skeleton = reader.ReadSkeletonData(skeletonText);
        return (new Skeleton(skeleton), skeleton.FindAnimation(track) ??
            throw new InvalidDataException($"Spine 成品缺少动作轨「{track}」"));
    }

    private sealed class ClipTextureLoader : Spine.TextureLoader
    {
        public void Load(AtlasPage page, string path)
        {
            using var image = new Image();
            if (image.LoadPngFromBuffer(File.ReadAllBytes(path)) != Error.Ok)
                throw new InvalidDataException($"成品图片无法读取：{path}");
            page.rendererObject = ImageTexture.CreateFromImage(image);
        }

        public void Unload(object texture) { }
    }
}
