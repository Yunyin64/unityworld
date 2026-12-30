using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Exploration;
using Hex = Xianxia.Client.Exploration.ExplorationHexProjection;

namespace Xianxia.Client.UI.SectWorld;

public partial class SectAtlas
{
    private static readonly Color Ink = new("0b2428");
    private static readonly Color Gold = new("ffda8a");
    private static readonly Color Jade = new("95e8ce");
    private static readonly Color JadeWhite = new("fff6df");
    private readonly record struct Banner(Rect2 Bounds, int Id, TileId Tile);
    private readonly record struct RegionTitle(Vector2 Point, string Name, bool Major);
    private readonly record struct Site(TileId Tile, LandMarkDefine[] Marks);
    private readonly List<Banner> banners = [];
    private readonly List<RegionTitle> titles = [];
    private readonly List<Site> landmarks = [];
    private readonly Dictionary<string, Texture2D?> icons = [];
    private readonly List<Rect2> occupied = [];
    private readonly List<(TileId Tile, string Text)> visibleSites = [];
    private readonly Dictionary<TileId, string> memberNames = [];
    private Sect? selectedSect;

    internal void ShowMembers(int? sectId)
    {
        selectedSect = sectId is int id ? SectMgr.Instance.GetById(id) : null;
        var sect = selectedSect ?? data.Player;
        memberNames.Clear();
        foreach (var group in sect.GetMemberIds().Where(data.Locations.ContainsKey).GroupBy(n => data.Locations[n]))
        {
            var name = NpcMgr.Instance.GetById(group.First()).GetName();
            int total = group.Count();
            memberNames[group.Key] = total == 1 ? name : $"{name}等{total}人";
        }
        if (selectedSect != null && memberNames.Count > 0)
            Frame(memberNames.Keys.ToArray(), 52);
        QueueRedraw();
    }

    private void RefreshPlaces()
    {
        var catalog = GameDataMgr.Instance.MapCatalog;
        var plane = data.Plane;
        titles.Clear();
        foreach (var region in RegionMgr.Instance.GetByPlane(plane.Id.Value)
                     .OrderByDescending(r => r.IsFixed).ThenByDescending(r => r.OwnedTiles.Count))
        {
            // 强制地区的锚点可能在地图一角。按这次生成的实际地格求标注中心。
            if (region.OwnedTiles.Count == 0) continue;
            var point = Vector2.Zero;
            foreach (var id in region.OwnedTiles) point += Hex.Project(id, 1);
            point /= region.OwnedTiles.Count;
            titles.Add(new(point, catalog.Regions[region.DefineId].DisplayName, region.IsFixed));
        }

        banners.Clear();
        landmarks.Clear();
        icons.Clear();
        var mgr = LandMarkMgr.Instance;
        foreach (var id in mgr.GetByPlane(plane.Id.Value).Select(m => m.Position).Distinct())
        {
            // 同格主、附地标使用正式观察顺序。隐蔽或失效的实例也不能显示图标和名称。
            var marks = plane.Tiles[id].LandMarkIds.Select(mgr.GetById)
                .Where(m => m.IsActive).Select(m => catalog.LandMarks[m.DefineId])
                .Where(m => !m.IsHide && m.DrawType != "None").ToArray();
            if (marks.Length > 0) landmarks.Add(new(id, marks));
        }
        landmarks.Sort((a, b) => b.Marks[0].IsSingleton.CompareTo(a.Marks[0].IsSingleton));
    }

    private (string Type, Texture2D? Image) Icon(LandMarkDefine definition)
    {
        string address = definition.ImagePath;
        string type = definition.DrawType;
        if (type is not ("Icon" or "TerrainMask") || string.IsNullOrWhiteSpace(address)) return (type, null);
        if (!icons.TryGetValue(address, out var texture))
        {
            icons[address] = texture = GameBootstrap.Assets.Texture(address);
            if (texture == null) GD.PushWarning($"[SectAtlas] 地标 {definition.ID} 未找到图片 {address}");
        }
        return (type, texture);
    }

    private void PaintSites()
    {
        ExplorationArt.ClearLandmarkShaders(this);
        visibleSites.Clear();
        if (!sites) return;
        var bounds = new Rect2(Vector2.Zero, Size).Grow(edge);
        var symbol = GameBootstrap.Assets.UiImage("map.landmark");
        var size = Vector2.One * Mathf.Clamp(edge * 1.35f, 9, 23);
        foreach (var place in landmarks)
        {
            var at = Project(place.Tile);
            if (!bounds.HasPoint(at)) continue;
            var mark = place.Marks[0];
            if (edge >= DetailEdge)
                ExplorationArt.DrawMapLandmarks(this, at, edge, place.Marks.Select(Icon).ToArray());
            else
            {
                if (edge < 8 && !mark.IsSingleton) continue;
                DrawTextureRect(symbol, new Rect2(at - size / 2, size), false, Gold);
            }
            if (edge >= 18 || edge >= 8 && mark.IsSingleton)
                visibleSites.Add((place.Tile, mark.DisplayName));
        }
    }

    private Banner? BannerAt(Vector2 point)
    {
        if (sects)
            foreach (var banner in banners)
                if (banner.Bounds.HasPoint(point)) return banner;
        return null;
    }

    private void PaintLabels()
    {
        banners.Clear();
        occupied.Clear();
        var bounds = new Rect2(Vector2.Zero, Size);
        var brush = GetThemeFont("font", "DisplayAccentHeading");
        var body = GetThemeDefaultFont();
        var origin = Origin;

        // 同格时把代表成员的旗记、人物点分开。旗记不绘制领地边界。
        if (people && edge >= 6)
        {
            foreach (var (tile, group) in data.People)
            {
                var point = Project(tile);
                if (!bounds.HasPoint(point)) continue;
                if (edge >= DetailEdge) point += new Vector2(.37f, .23f) * edge;
                float radius = edge < 16 ? 2.1f : group.Count > 1 ? 4.4f : 3.3f;
                DrawCircle(point, radius + 1.5f, Ink, true, -1, true);
                DrawCircle(point, radius, JadeWhite, true, -1, true);
            }
        }
        if (sects)
        {
            foreach (var (id, tile) in data.Banners)
            {
                var point = Project(tile);
                if (!bounds.HasPoint(point)) continue;
                bool home = id == data.Player.Id;
                float radius = home ? 10 : edge < 7 ? 4 : 7;
                Vector2[] diamond = [point + Vector2.Up * radius, point + Vector2.Right * radius * .75f,
                    point + Vector2.Down * radius, point + Vector2.Left * radius * .75f, point + Vector2.Up * radius];
                DrawPolyline(diamond, Ink, 5, true);
                DrawPolyline(diamond, home ? Gold : Jade, 2.5f, true);
                if (home) DrawCircle(point, 3, Gold);
            }
        }

        // 标注逐级让位。先锁定起终点与本门，再放地名、其他组织和近景细节。
        if (route.Count > 1)
        {
            Endpoint(Project(route[0]), "起", Jade, brush);
            Endpoint(Project(route[^1]), "终", Gold, brush);
        }
        occupied.Add(new Rect2(Project(selected) - Vector2.One * 9, Vector2.One * 18));
        if (sects)
        {
            if (selectedSect != null && selectedSect != data.Player) LabelSect(selectedSect);
            LabelSect(data.Player);
        }
        if (people)
        {
            var tint = selectedSect == null || selectedSect == data.Player ? Gold : Jade;
            foreach (var (tile, names) in memberNames)
            {
                var point = Project(tile);
                if (!bounds.HasPoint(point)) continue;
                float radius = Mathf.Clamp(edge * .37f, 5, 17);
                DrawCircle(point, radius, Ink, false, 4, true);
                DrawCircle(point, radius, tint, false, 2, true);
                if (edge < 10) continue;
                point.Y += Mathf.Max(22, edge * .5f);
                if (Reserve(point, names, body, 16, 5) is { } nameArea)
                    Letter(nameArea, names, body, 16, tint, 4);
            }
        }
        if (regions)
        {
            foreach (var region in titles)
            {
                var point = origin + region.Point * edge;
                if (!bounds.HasPoint(point)) continue;
                int size = region.Major ? 25 : edge < 7 ? 16 : 21;
                if (edge >= DetailEdge) point.Y -= edge * .65f + 24;
                if (Reserve(point, region.Name, brush, size, 4) is { } area)
                    Letter(area, region.Name, brush, size, region.Major ? Gold : JadeWhite, 5);
            }
        }
        if (sects)
            foreach (var sect in data.Sects)
                if (sect != data.Player && sect != selectedSect) LabelSect(sect);

        if (people && edge >= 21)
        {
            foreach (var (tile, group) in data.People)
            {
                if (memberNames.ContainsKey(tile)) continue;
                var point = Project(tile);
                if (!bounds.HasPoint(point)) continue;
                point.Y += Mathf.Max(19, edge * .48f);
                var name = group.Count == 1 ? group[0].GetName() : $"{group[0].GetName()}等{group.Count}人";
                if (Reserve(point, name, body, 15, 4) is { } area)
                    Letter(area, name, body, 15, JadeWhite, 4);
            }
        }
        foreach (var (tile, name) in visibleSites)
        {
            var point = Project(tile) + Vector2.Down * Mathf.Max(19, edge * .56f);
            if (Reserve(point, name, body, 15, 3) is { } area) Letter(area, name, body, 15, Gold, 4);
        }

        void LabelSect(Sect sect)
        {
            if (!data.Banners.TryGetValue(sect.Id, out var tile)) return;
            var point = Project(tile);
            if (!bounds.HasPoint(point)) return;
            bool home = sect.Id == data.Player.Id;
            if (!home && edge < 5 && sect.MemberCount < 4) return;
            int size = home ? 19 : 16;
            float offset = Mathf.Max(29, edge * .52f + 10);
            var area = Reserve(point + Vector2.Up * offset, sect.Name, brush, size, 9);
            if (area == null && (home || edge >= DetailEdge))
                area = Reserve(point + Vector2.Down * offset, sect.Name, brush, size, 9);
            if (area is not { } rect) return;
            DrawStyleBox(GameBootstrap.Assets.UiStyle("badge"), rect);
            Letter(rect, sect.Name, brush, size, home ? Gold : Jade, 2);
            banners.Add(new(rect, sect.Id, tile));
        }
    }

    private Rect2? Reserve(Vector2 center, string text, Font font, int size, int margin)
    {
        float width = font.GetStringSize(text, fontSize: size).X + margin * 2;
        var extent = new Vector2(width, size + 10);
        var rect = new Rect2((center - extent * .5f).Round(), extent);
        if (!new Rect2(Vector2.Zero, Size).Encloses(rect)) return null;
        foreach (var other in occupied)
            if (other.Intersects(rect)) return null;
        occupied.Add(rect.Grow(5));
        return rect;
    }

    private void Letter(Rect2 area, string text, Font font, int size, Color tint, int stroke)
    {
        var at = new Vector2(area.Position.X, area.GetCenter().Y + (font.GetAscent(size) - font.GetDescent(size)) * .5f);
        DrawStringOutline(font, at.Round(), text, HorizontalAlignment.Center, area.Size.X, size, stroke, Ink);
        DrawString(font, at.Round(), text, HorizontalAlignment.Center, area.Size.X, size, tint);
    }

    private void Endpoint(Vector2 point, string label, Color color, Font font)
    {
        if (!new Rect2(Vector2.Zero, Size).HasPoint(point)) return;
        var area = new Rect2(point - Vector2.One * 12, Vector2.One * 24);
        occupied.Add(area);
        DrawCircle(point, 12, Ink, true, -1, true);
        DrawCircle(point, 12, color, false, 1.6f, true);
        Letter(area, label, font, 15, color, 1);
    }

    private void PaintRoute()
    {
        if (route.Count < 2) return;
        var points = new Vector2[route.Count];
        for (int i = 0; i < points.Length; i++) points[i] = Project(route[i]);
        DrawPolyline(points, new Color(Ink, .91f), 5.5f, true);
        DrawPolyline(points, Gold, 2.7f, true);
        if (edge < 10) return;
        for (int i = 1; i < points.Length - 1; i++) DrawCircle(points[i], 3, Gold, true, -1, true);
    }

    private void Highlight(TileId tile, Color color)
    {
        var point = Project(tile);
        var outline = Hex.Outline(point, edge);
        DrawColoredPolygon(outline, new Color(color, .18f));
        if (edge < 16)
        {
            DrawCircle(point, 13, Ink, false, 4, true);
            DrawCircle(point, 13, color, false, 2, true);
        }
        Vector2[] border = [.. outline, outline[0]];
        DrawPolyline(border, Ink, 4, true);
        DrawPolyline(border, color, 2, true);
    }
}
