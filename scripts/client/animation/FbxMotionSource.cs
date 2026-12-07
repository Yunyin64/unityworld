using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Xianxia.Client.MotionEditing;

internal sealed class FbxMotionSource
{
    internal static readonly string[] JointNames =
    [
        "Hips", "Chest", "Neck", "Head",
        "UpperArm_L", "Forearm_L", "Hand_L", "Thigh_L", "Shin_L", "Foot_L",
        "UpperArm_R", "Forearm_R", "Hand_R", "Thigh_R", "Shin_R", "Foot_R"
    ];

    private static readonly string[][] Aliases =
    [
        ["hips", "pelvis"], ["chest", "spine2", "upperchest", "spine1", "spine"], ["neck", "neck1"], ["head"],
        ["upperarml", "leftarm", "leftupperarm", "arml"], ["forearml", "leftforearm", "leftlowerarm", "lowerarml"], ["handl", "lefthand", "leftwrist"],
        ["thighl", "leftupleg", "leftthigh", "upperlegl"], ["shinl", "leftleg", "leftlowerleg", "calfl"], ["footl", "leftfoot", "leftankle"],
        ["upperarmr", "rightarm", "rightupperarm", "armr"], ["forearmr", "rightforearm", "rightlowerarm", "lowerarmr"], ["handr", "righthand", "rightwrist"],
        ["thighr", "rightupleg", "rightthigh", "upperlegr"], ["shinr", "rightleg", "rightlowerleg", "calfr"], ["footr", "rightfoot", "rightankle"]
    ];

    private readonly AnimationPlayer player;
    private readonly Skeleton3D skeleton;
    private readonly int[] indices;
    private readonly Node3D?[] jointNodes;
    internal readonly Node3D Root;
    internal readonly string[] Takes;
    internal readonly float Rate;
    internal string Take { get; private set; } = "";
    internal double Duration => player.GetAnimation(Take).Length;
    internal int LastFrame => Math.Max(0, (int)Math.Ceiling(Duration * Rate - 0.0001));

    internal FbxMotionSource(string path, Node3D host)
    {
        using var document = new FbxDocument();
        using var state = new FbxState();
        string mappingPath = System.IO.Path.ChangeExtension(path, ".joints.json");
        var mapping = System.IO.File.Exists(mappingPath)
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(System.IO.File.ReadAllText(mappingPath)) ?? new()
            : new();
        // FBX 的时间模式以文件元数据为准，未知时按 30 帧/秒取样。
        Rate = FbxFrameRate.Read(path);
        var error = document.AppendFromFile(path, state);
        if (error != Error.Ok) throw new InvalidDataException($"无法读取 FBX（{error}）");
        if (document.GenerateScene(state, Rate, false, false) is not Node3D root)
            throw new InvalidDataException("FBX 未生成 3D 场景");
        Root = root;
        try
        {
            var players = root.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().ToArray();
            player = players.SingleOrDefault(candidate => candidate.GetAnimationList().Any(name => name != "RESET"))
                ?? throw new InvalidDataException("未找到可播放的动作片段");
            Takes = player.GetAnimationList().Where(name => name != "RESET").ToArray();
            player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;

            var skeletons = root.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().ToArray();
            var candidates = skeletons.Select(body => (
                Skeleton: body, Indices: Resolve(Enumerable.Range(0, body.GetBoneCount()).Select(body.GetBoneName).ToArray(), mapping)))
                .OrderByDescending(body => body.Indices.Count(index => index >= 0)).ToArray();
            if (candidates.Length > 0)
            {
                var best = candidates[0];
                if (candidates.Length > 1 && candidates[1].Indices.Count(index => index >= 0) == best.Indices.Count(index => index >= 0))
                    throw new InvalidDataException("存在多个匹配程度相同的骨架");
                skeleton = best.Skeleton;
                indices = best.Indices;
                jointNodes = [];
            }
            else
            {
                // 无蒙皮 FBX 也可能将关节导入为普通 Node3D。
                var nodes = root.FindChildren("*", "Node3D", true, false).OfType<Node3D>().Prepend(root).ToArray();
                indices = Resolve(nodes.Select(node => node.Name.ToString()).ToArray(), mapping);
                jointNodes = indices.Select(index => index < 0 ? null : nodes[index]).ToArray();
                skeleton = null!;
            }
            string[] missing = JointNames.Where((_, index) => indices[index] < 0).ToArray();
            if (missing.Length != 0) throw new InvalidDataException($"片段「{Takes[0]}」缺少必要关节 {string.Join("、", missing)}");
            root.Visible = false;
            host.AddChild(root);
        }
        catch
        {
            root.Free();
            throw;
        }
    }

    internal void Select(string take)
    {
        player.Stop();
        if (skeleton != null) skeleton.ResetBonePoses();
        if (player.HasAnimation("RESET"))
        {
            player.Play("RESET");
            player.Advance(0);
            player.Stop();
        }
        Take = take;
        player.Play(take);
        player.Advance(0);
        player.Pause();
    }

    internal double TimeOf(int frame) => Math.Min(Duration, frame / (double)Rate);

    internal Transform3D[] Sample(double seconds)
    {
        player.Seek(seconds, true, true);
        if (skeleton == null) return jointNodes.Select(node => node!.GlobalTransform).ToArray();
        var world = skeleton.GlobalTransform;
        return indices.Select(index => world * skeleton.GetBoneGlobalPose(index)).ToArray();
    }

    private static int[] Resolve(string[] names, Dictionary<string, string> mapping)
    {
        string[] normalized = names.Select(Normalize).ToArray();
        var indices = new int[JointNames.Length];
        for (int joint = 0; joint < JointNames.Length; joint++)
        {
            if (mapping.TryGetValue(JointNames[joint], out string? exact))
            {
                indices[joint] = Array.IndexOf(names, exact);
                continue;
            }
            indices[joint] = -1;
            foreach (string alias in Aliases[joint])
            {
                int index = Array.IndexOf(normalized, alias);
                if (index < 0) continue;
                indices[joint] = Array.LastIndexOf(normalized, alias) == index ? index : -1;
                break;
            }
        }
        return indices;
    }

    private static string Normalize(string name)
    {
        string key = new(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        return key.StartsWith("mixamorig", StringComparison.Ordinal) ? key["mixamorig".Length..] : key;
    }
}
