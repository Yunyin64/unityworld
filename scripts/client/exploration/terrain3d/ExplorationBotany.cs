using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Xianxia.Client.Exploration;

/// <summary>读出可批量实例化的地表部件。树干和树冠仍共用同一批坐标，风动只影响树冠。</summary>
internal static class ExplorationBotany
{
    internal static Dictionary<string, Mesh> LoadMeshes()
    {
        var model = GD.Load<PackedScene>("res://assets/art/exploration/terrain3d/scenery.glb").Instantiate<Node3D>();
        try
        {
            // 模型在原点按实际尺度制作，网格本身持有顶点、法线、颜色和纹理坐标。
            return model.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>()
                .ToDictionary(part => part.Name.ToString(), part => part.Mesh);
        }
        finally { model.Free(); }
    }
}
