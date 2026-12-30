using System;
using System.Linq;
using Godot;
using UnityWorld.Game.Domain;
using Hex = Xianxia.Client.Exploration.ExplorationHexProjection;

namespace Xianxia.Client.UI.SectWorld;

public partial class SectAtlas
{
    private static readonly BaseElementType[] Elements =
    [
        BaseElementType.None, BaseElementType.Jin, BaseElementType.Mu, BaseElementType.Shui,
        BaseElementType.Huo, BaseElementType.Tu
    ];

    private int element;
    private ArrayMesh? aura;

    internal float AuraAt(TileId tile) => data.Plane.GetEffectiveAura(tile).Get(Elements[element]);

    internal void SetAura(int element)
    {
        if (this.element == element) return;
        this.element = element;
        RefreshAura();
        QueueRedraw();
    }

    // 元气随时间变化。每次重新打开天下或更换五行时重取，用一张网格承接当前图层。
    private void RefreshAura()
    {
        aura?.Dispose();
        aura = null;
        if (element == 0 || data == null) return;
        var plane = data.Plane;
        var type = Elements[element];
        var tint = UiPalette.Get("element." + type);
        var cells = plane.Tiles.Keys.Select(id => (Id: id, Value: plane.GetEffectiveAura(id).Get(type)))
            .OrderBy(cell => cell.Value).ToArray();
        var corners = Hex.Outline(Vector2.Zero, 1);
        var vertices = new Vector2[cells.Length * 6];
        var colors = new Color[vertices.Length];
        var indices = new int[cells.Length * 12];
        int index = 0;
        for (int first = 0; first < cells.Length;)
        {
            int end = first + 1;
            while (end < cells.Length && cells[end].Value == cells[first].Value) end++;
            // 并列地格取相同的平均名次，避免一片同浓度的平原被涂成深浅不一。
            float rank = (first + end) * .5f / cells.Length;
            var shade = rank < .9f ? Ink.Lerp(tint, rank / .9f) : tint.Lerp(JadeWhite, (rank - .9f) * 6);
            var color = new Color(shade, .82f);
            for (int i = first; i < end; i++)
            {
                var point = Hex.Project(cells[i].Id, 1);
                int start = i * 6;
                for (int k = 0; k < 6; k++)
                {
                    vertices[start + k] = point + corners[k];
                    colors[start + k] = color;
                }
                for (int k = 1; k <= 4; k++)
                {
                    indices[index++] = start;
                    indices[index++] = start + k;
                    indices[index++] = start + k + 1;
                }
            }
            first = end;
        }
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        aura = new ArrayMesh();
        aura.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
    }

    private void PaintAura()
    {
        if (aura != null)
            DrawMesh(aura, null, new Transform2D(Vector2.Right * edge, Vector2.Down * edge, Origin));
    }
}
