using System.Linq;
using Godot;

namespace Xianxia.Client.Exploration;

/// <summary>建筑外形随本代模型替换。只给各网格绑定材质，供常规和水墨模式切换。</summary>
internal static class ExplorationArchitecture3D
{
    internal static Node3D Build(bool gate)
    {
        var model = gate ? "res://assets/art/exploration/terrain3d/gate.glb"
            : "res://assets/art/exploration/terrain3d/pavilion.glb";
        var root = GD.Load<PackedScene>(model).Instantiate<Node3D>();
        // 材质分区与模型节点同名。地形系统仍按真实地标决定建筑类型和位置。
        foreach (var part in root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            part.MaterialOverride = GD.Load<Material>($"res://assets/presentation/materials/scenery/{part.Name}.tres");
        return root;
    }
}
