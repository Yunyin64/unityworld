using Godot;
using System.Linq;

namespace Xianxia.Client.Exploration;

/// <summary>使用羽龙模型自带的骨架、权重、顶点设色与关节动作。</summary>
internal static class ExplorationInkDragonMesh
{
    internal const string FlightClip = "Cloud_Flight";

    internal static Node3D Instantiate(out AnimationPlayer player, out Skeleton3D skeleton)
    {
        var root = GD.Load<PackedScene>("res://assets/art/exploration/terrain3d/cloud_guard.glb").Instantiate<Node3D>();
        skeleton = root.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().Single();
        var material = GD.Load<ShaderMaterial>("res://assets/presentation/materials/scenery/FeatherGuard.tres");
        foreach (var mesh in root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            mesh.MaterialOverride = material;
            // 飞行中长尾会折向另一侧，按完整动作的活动范围参与裁剪。
            mesh.CustomAabb = new Aabb(new Vector3(-1.5f, -.95f, -1.3f), new Vector3(3f, 1.9f, 2.7f));
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }

        player = root.GetNode<AnimationPlayer>("AnimationPlayer");
        player.GetAnimation(FlightClip).LoopMode = Animation.LoopModeEnum.Linear;
        return root;
    }
}
