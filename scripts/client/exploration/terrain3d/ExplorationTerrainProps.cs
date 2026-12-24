using System.Collections.Generic;
using Godot;
using UnityWorld.Core;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Exploration;

/// <summary>树木、岩石和草丛使用共享的立体模型。格心和邻域共同控制布点密度。</summary>
internal static class ExplorationTerrainProps
{
    private const string Materials = "res://assets/presentation/materials/scenery/";

    internal static Node3D Build(ExplorationTerrainSource source, ExplorationTerrainSurface surface)
    {
        var props = new Node3D { Name = "Scenery" };
        var meshes = ExplorationBotany.LoadMeshes();
        var firs = new List<Prop>();
        var trees = new List<Prop>();
        var rocks = new List<Prop>();
        var grass = new List<Prop>();
        var flowers = new List<Prop>();
        foreach (var id in source.Visible)
        {
            var cell = source.Cells[id];
            if (cell.StillWater) continue;
            var center = ExplorationTerrainSurface.Center(id);
            var rng = new Rng(unchecked(source.Seed ^ (id.Q * 73856093) ^ (id.R * 19349663)));
            for (int i = 0; i < 152; i++)
            {
                var p = center + new Vector2(rng.Range(-.99f, .99f), rng.Range(-.86f, .86f));
                if (ExplorationTerrainSurface.CellAt(p) != id) continue;
                var sample = surface.Sample(p);
                if (source.Gate is TileId gate)
                {
                    var local = p - ExplorationTerrainSurface.Center(gate);
                    if (new Vector2(local.X * .78f, local.Y * .88f).LengthSquared() < .95f)
                        continue;
                }
                if (sample.Depth > -.046f || sample.Ground < .045f || sample.Trail > .34f ||
                    (cell.Landmark.Length > 0 && p.DistanceSquaredTo(center) < .29f)) continue;
                float scale = rng.Range(.62f, 1.14f);
                float rotation = rng.Range(0f, Mathf.Tau);
                float tint = rng.Range(.78f, 1.18f);
                var at = ExplorationTerrainSurface.At(p, sample.Ground - .018f);
                if (i < 44)
                {
                    float woodland = Mathf.Pow(sample.Trees, 1.6f) * (1f - sample.Mountain * .63f);
                    if (rng.Range(0f, 1f) > woodland * .96f || sample.Snow > .69f ||
                        surface.Normal(p).Y < .81f) continue;
                    (rng.Range(0f, 1f) > .27f ? firs : trees).Add(new(at, scale * rng.Range(.56f, 1.04f), rotation, tint));
                }
                else if (i < 56)
                {
                    float slope = 1f - surface.Normal(p).Y;
                    if (slope < .33f && rng.Range(0f, 1f) < .17f + slope)
                        rocks.Add(new(at - Vector3.Up * .026f, scale * rng.Range(.50f, 1.13f), rotation, tint));
                }
                else if (sample.Snow < .49f && sample.Mountain < .63f)
                {
                    grass.Add(new(at, scale, rotation, tint));
                    if (i % 9 == 0 && sample.Trees < .72f) flowers.Add(new(at, scale, rotation, tint));
                }
            }

            if (cell.Landmark.Length > 0)
            {
                var height = surface.Sample(center).Ground;
                if (source.Gate == id || source.Trail != null)
                {
                    var structure = ExplorationArchitecture3D.Build(source.Gate == id);
                    structure.Position = ExplorationTerrainSurface.At(center, height);
                    props.AddChild(structure);
                }
                else props.AddChild(new MeshInstance3D
                {
                    Name = "Landmark",
                    Mesh = meshes["Landmark"],
                    MaterialOverride = PropMaterial(),
                    Position = ExplorationTerrainSurface.At(center, height - .07f)
                });
            }
        }
        // 同一模型多次使用仍然只提交一批实例，保留坐标、遮挡类别和关卡随机数顺序。
        AddBatch(props, "FirTrunks", meshes["FirTrunks"], firs);
        AddBatch(props, "FirBoughs", meshes["FirBoughs"], firs, material: GD.Load<ShaderMaterial>(Materials + "FirBoughs.tres"));
        AddBatch(props, "BroadleafTrunks", meshes["BroadleafTrunks"], trees);
        AddBatch(props, "BroadleafCanopies", meshes["BroadleafCanopies"], trees, material: GD.Load<ShaderMaterial>(Materials + "BroadleafCanopies.tres"));
        AddBatch(props, "Stones", meshes["Stones"], rocks, material: GD.Load<StandardMaterial3D>(Materials + "Masonry.tres"), outline: OutlineProfile.Stone);
        AddBatch(props, "Grass", meshes["Grass"], grass, false, outline: OutlineProfile.Off);
        AddBatch(props, "Flowers", meshes["Flowers"], flowers, false, outline: OutlineProfile.Off);
        return props;
    }

    private static void AddBatch(Node3D parent, string name, Mesh mesh, List<Prop> props, bool shadow = true,
        Material? material = null, OutlineProfile outline = OutlineProfile.Foliage)
    {
        if (props.Count == 0) return;
        var batch = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh,
            InstanceCount = props.Count
        };
        for (int i = 0; i < props.Count; i++)
        {
            var prop = props[i];
            var basis = new Basis(Vector3.Up, prop.Angle).Scaled(Vector3.One * prop.Scale);
            batch.SetInstanceTransform(i, new Transform3D(basis, prop.Position));
            batch.SetInstanceColor(i, new Color(prop.Tint, prop.Tint, prop.Tint, 1));
        }
        var instance = new MultiMeshInstance3D
        {
            Name = name, Multimesh = batch, MaterialOverride = material ?? PropMaterial(),
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
        };
        ExplorationOutline3D.Mark(instance, outline);
        parent.AddChild(instance);
    }

    private static StandardMaterial3D PropMaterial() => GD.Load<StandardMaterial3D>(Materials + "Vegetation.tres");

    private readonly record struct Prop(Vector3 Position, float Scale, float Angle, float Tint);
}
