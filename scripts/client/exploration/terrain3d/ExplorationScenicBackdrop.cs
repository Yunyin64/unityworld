using Godot;
using System.Linq;

namespace Xianxia.Client.Exploration;

/// <summary>固定远山来自独立模型，不参与可走地块的高度采样和选格。</summary>
internal static class ExplorationScenicBackdrop
{
    internal static MeshInstance3D Build()
    {
        var model = GD.Load<PackedScene>("res://assets/art/exploration/terrain3d/mist_cliffs.glb").Instantiate<Node3D>();
        // 将远山作为单个分类对象交给描边与水墨切换，模型顶点已按样板世界坐标制作。
        var cliffs = model as MeshInstance3D
            ?? model.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Single();
        var backdrop = new MeshInstance3D
        {
            Name = "MistCliffs",
            Mesh = cliffs.Mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = GD.Load<ShaderMaterial>("res://assets/presentation/materials/world/distant_material.tres")
        };
        model.Free();
        return backdrop;
    }
}
