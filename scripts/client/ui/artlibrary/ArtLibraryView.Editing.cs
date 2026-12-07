using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xianxia.Client.ArtLibrary;
using Xianxia.Client.UI.Templates;

namespace Xianxia.Client.UI.ArtLibrary;

public partial class ArtLibraryView
{
    private ArtDraft? draft;
    private Image? original;
    private byte[] sourceBytes = [];
    private string? revision;
    private string? snapshot;
    private bool owned;
    private string mode = "图片";
    private bool cutting;
    private readonly Stack<ArtDraft> undo = new();
    private readonly Stack<ArtDraft> redo = new();
    private ArtDraft? dragStart;
    private ArtTemplate[] templates = [];
    private Vector2?[] targets = [null, null];
    private Label? pointInfo;
    private bool Dirty => draft != null && JsonSerializer.Serialize(draft, ArtDraft.Json) != snapshot;

    private void StartDraft(ArtCatalog.Entry? entry, byte[]? imported = null, string name = "")
    {
        if (draft == null) scrollPosition = gallery.ScrollVertical;
        using var decoded = new Image();
        ArtDraft next;
        string? nextRevision = null;
        bool canOverwrite = false;
        if (entry is { AuthorId: not null, Root: not null })
        {
            var package = new ArtPackageStore(entry.Root, readOnly: store == null || entry.Root != store.Root);
            (next, imported, nextRevision) = package.Open(entry.AuthorId);
            canOverwrite = store != null && string.Equals(package.Root, store.Root, StringComparison.OrdinalIgnoreCase);
            if (ClientAssets.Decode(imported, decoded) != Error.Ok) throw new InvalidDataException("包内原图无法读取。");
            if (!next.SourceSize.SequenceEqual(new[] { decoded.GetWidth(), decoded.GetHeight() }))
                throw new InvalidDataException("包内原图尺寸与编辑记录不一致。");
        }
        else
        {
            if (entry == null)
            {
                if (imported == null || decoded.LoadPngFromBuffer(imported) != Error.Ok)
                    throw new InvalidDataException($"无法读取 PNG：{name}");
            }
            else
            {
                var asset = catalog.Read(entry, decoded) ?? throw new InvalidDataException("原图缺失或无法读取。");
                imported = entry.Address.EndsWith(".webp") ? decoded.SavePngToBuffer() : asset.Bytes.ToArray();
            }
            next = new ArtDraft { Name = entry?.Name ?? name, Category = entry?.Category ?? "未分类",
                SourceSize = [decoded.GetWidth(), decoded.GetHeight()], Canvas = [0, 0, decoded.GetWidth(), decoded.GetHeight()] };
            next.SetPaths();
        }
        ArtPackageStore.CheckSize(decoded.GetWidth(), decoded.GetHeight());
        decoded.Convert(Image.Format.Rgba8);
        original?.Dispose();
        original = (Image)decoded.Duplicate();
        sourceBytes = imported!;
        draft = next;
        owned = canOverwrite;
        revision = canOverwrite ? nextRevision : null;
        snapshot = entry == null ? null : JsonSerializer.Serialize(next, ArtDraft.Json);
        selected = entry;
        openedAddress = entry?.Address;
        undo.Clear();
        redo.Clear();
        canvas.Selected = -1;
        ReadTemplates();
        OpenEditor("图片");
    }

    private void ReadTemplates()
    {
        var all = new List<ArtTemplate>();
        void Add(ArtTemplate template)
        {
            template.Validate();
            if (all.Any(existing => existing.Id == template.Id)) throw new InvalidDataException($"模板 {template.Id} 已存在。");
            all.Add(template);
        }
        foreach (var template in JsonSerializer.Deserialize<ArtTemplate[]>(
            Godot.FileAccess.GetFileAsString("res://assets/presentation/limb_art_templates.json"), ArtDraft.Json) ?? [])
            Add(template);

        var roots = GameBootstrap.Assets.EnabledMods.Select(mod => mod.Root).Append(store?.Root).Distinct();
        foreach (string? root in roots)
        {
            if (root == null || !Directory.Exists(Path.Combine(root, "templates"))) continue;
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "templates"), "*.json"))
            {
                try { Add(JsonSerializer.Deserialize<ArtTemplate>(File.ReadAllBytes(file), ArtDraft.Json)!); }
                catch (Exception error) { GD.PushWarning($"{file}：{error.Message}"); }
            }
        }
        templates = all.ToArray();
    }

    private void OpenEditor(string nextMode)
    {
        mode = nextMode;
        cutting = false;
        targets = [null, null];
        gallery.Hide();
        search.Hide();
        source.Hide();
        partFilter.Hide();
        canvas.Show();
        modes.Show();
        GetNode<Button>("%Import").Hide();
        foreach (string name in new[] { "Back", "Save", "Copy" }) GetNode<Button>("%" + name).Show();
        Clear(navigation);
        foreach (var entry in results)
        {
            var button = AddButton(navigation, entry.Name, () => Open(entry));
            if (entry == selected) button.ThemeTypeVariation = "SelectedButton";
        }
        Clear(modes);
        foreach (string item in draft!.Part == null ? new[] { "图片", "标定为角色部件" } : new[] { "图片", "标关节", "试摆", "标准件预览" })
        {
            AddButton(modes, item, () => OpenEditor(item == "标定为角色部件" ? "标关节" : item)).ThemeTypeVariation =
                item == mode ? "SelectedButton" : "";
        }
        AddButton(modes, "适应画布", canvas.Fit);
        if (mode == "图片")
        {
            var crop = AddButton(modes, "框选裁切", () => { cutting = !cutting; UpdateCanvas(false); });
            crop.Name = "Crop";
        }
        if (mode == "标关节")
        {
            AddButton(modes, "撤销", () => RestoreHistory(undo, redo));
            AddButton(modes, "重做", () => RestoreHistory(redo, undo));
        }
        DrawProperties();
        UpdateCanvas();
        Callable.From(canvas.Fit).CallDeferred();
    }

    private void DrawProperties()
    {
        var item = draft!;
        Clear(properties);
        pointInfo = null;
        if (mode == "图片")
        {
            AddLabel(properties, "显示名称");
            var name = new LineEdit { Text = item.Name };
            properties.AddChild(name);
            name.TextChanged += value => { item.Name = value; UpdateTitle(); };
            AddLabel(properties, $"原图  {item.SourceSize[0]} × {item.SourceSize[1]}");
            AddLabel(properties, "四边留白（px）\n正数增加留白，负数裁切");
            int[] margin = [-item.Canvas[0], -item.Canvas[1], item.Canvas[0] + item.Canvas[2] - item.SourceSize[0],
                item.Canvas[1] + item.Canvas[3] - item.SourceSize[1]];
            for (int i = 0; i < margin.Length; i++)
            {
                int index = i;
                Number(properties, new[] { "左", "上", "右", "下" }[i], margin[i], -16384, 16384, value =>
                {
                    margin[index] = (int)value;
                    item.Canvas = [-margin[0], -margin[1], item.SourceSize[0] + margin[0] + margin[2], item.SourceSize[1] + margin[1] + margin[3]];
                    UpdateCanvas();
                });
            }
        }
        else
        {
            AddLabel(properties, "目标部位（角色自身左右）");
            var part = new OptionButton { FitToLongestItem = false };
            part.AddItem("选择部位");
            foreach (var type in LimbArtGeometry.Parts)
            {
                part.AddItem("左" + type.Value);
                part.AddItem("右" + type.Value);
            }
            if (item.Part != null) part.Select(1 + Array.IndexOf(LimbArtGeometry.Parts.Keys.ToArray(), item.Part) * 2 + (item.Side == "right" ? 1 : 0));
            properties.AddChild(part);
            part.ItemSelected += index =>
            {
                if (index == 0) return;
                PushHistory(item.Copy());
                string kind = LimbArtGeometry.Parts.Keys.ElementAt(((int)index - 1) / 2);
                if (item.Part != kind) item.Anchors = null;
                item.Part = kind;
                item.Side = index % 2 == 1 ? "left" : "right";
                if (!templates.Any(template => template.Id == item.TemplateId && template.Part == kind))
                    item.TemplateId = templates.First(template => template.Part == kind).Id;
                OpenEditor(mode);
            };
            if (item.Part != null)
            {
                var available = templates.Where(template => template.Part == item.Part).ToArray();
                var templateSelect = new OptionButton { FitToLongestItem = false };
                var selectedTemplate = Array.FindIndex(available, template => template.Id == item.TemplateId);
                templateSelect.AddItem(selectedTemplate < 0 ? "缺少模板  " + item.TemplateId : "选择标准模板");
                foreach (var template in available) templateSelect.AddItem(template.Id);
                templateSelect.Select(selectedTemplate + 1);
                properties.AddChild(templateSelect);
                templateSelect.ItemSelected += index =>
                {
                    if (index == 0) return;
                    PushHistory(item.Copy());
                    item.TemplateId = available[(int)index - 1].Id;
                    OpenEditor(mode);
                };
                AddButton(properties, "另存模板", EditTemplate).Disabled = store == null || selectedTemplate < 0;
                pointInfo = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
                properties.AddChild(pointInfo);
                if (mode == "标关节") AddButton(properties, "对调两点", SwapPoints);
                if (mode == "试摆") AddButton(properties, "复位目标点", () => { targets = [null, null]; UpdateCanvas(); canvas.Fit(); });
                var export = AddButton(properties, "导出标准件", Export);
                export.Name = "ExportStandard";
                export.Disabled = store == null;
            }
        }
    }

    private static void Number(Node parent, string label, double initial, int min, int max, Action<double> set)
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        row.AddChild(new Label { Text = label, SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var field = new SpinBox { MinValue = min, MaxValue = max, Value = initial, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(field);
        field.ValueChanged += value => set(value);
    }

    private void EditTemplate()
    {
        var template = templates.First(t => t.Id == draft!.TemplateId);
        int[] size = (int[])template.Size.Clone();
        float[] start = (float[])template.Start.Clone(), end = (float[])template.End.Clone();
        var dialog = new ConfirmationDialog { Title = "另存标准模板", OkButtonText = "保存新模板", DialogHideOnOk = false };
        AddChild(dialog);
        var form = new VBoxContainer();
        dialog.AddChild(form);
        var id = new LineEdit { Text = "custom." + template.Part.ToLowerInvariant() + "." + Guid.NewGuid().ToString("N")[..8] };
        form.AddChild(id);
        Number(form, "画布宽", size[0], 1, 16384, value => size[0] = (int)value);
        Number(form, "画布高", size[1], 1, 16384, value => size[1] = (int)value);
        Number(form, "近端 X", start[0], 0, 16384, value => start[0] = (float)value);
        Number(form, "远端 X", end[0], 0, 16384, value => end[0] = (float)value);
        Number(form, "两点 Y", start[1], 0, 16384, value => start[1] = end[1] = (float)value);
        var note = new Label();
        form.AddChild(note);
        dialog.Confirmed += () =>
        {
            try
            {
                store!.SaveTemplate(new ArtTemplate(id.Text.Trim(), template.Part, size, start, end));
                PushHistory(draft!.Copy());
                draft!.TemplateId = id.Text.Trim();
                ReadTemplates();
                OpenEditor(mode);
                dialog.QueueFree();
            }
            catch (Exception error) { note.Text = error.Message; }
        };
        dialog.Canceled += dialog.QueueFree;
        TemplateDialogLayout.Show(dialog, new Vector2I(420, 360));
    }

    private void UpdateTitle()
    {
        GetNode<Label>("%Heading").Text = draft!.Name + (Dirty ? " · 未保存" : owned ? " · 已保存" : "");
        var save = GetNode<Button>("%Save");
        save.Text = owned ? "保存" : store == null ? "作者包不可写" : "保存副本到 " + store.Name;
        save.Disabled = store == null;
        if (properties.GetNodeOrNull<Button>("ExportStandard") is { } export)
            export.Text = !owned || Dirty ? "保存并导出" : "导出标准件";
        GetNode<Button>("%Copy").Disabled = store == null || !owned;
    }

    private ArtTemplate CurrentTemplate() => templates.FirstOrDefault(t => t.Part == draft!.Part && t.Id == draft.TemplateId)
        ?? throw new InvalidDataException($"请选择有效标准模板（{draft!.TemplateId ?? "未选择"}）。");

    private void UpdateCanvas(bool redrawTexture = true)
    {
        var item = draft!;
        var image = original!;
        canvas.Crop = cutting && mode == "图片" ? ApplyCrop : null;
        if (modes.GetNodeOrNull<Button>("Crop") is { } cropButton) cropButton.ThemeTypeVariation = cutting ? "SelectedButton" : "";
        canvas.ShowFrame = false;
        canvas.ShowPose = false;
        canvas.EditingPoints = false;
        if (redrawTexture) canvas.Overflow = false;
        canvas.HideTexture = false;
        canvas.Points = [null, null];
        status.Text = mode switch
        {
            "图片" => cutting ? "拖出新画布范围" : "滚轮缩放 · 中键平移",
            "试摆" => "拖动两个目标点试摆",
            _ => ""
        };
        try
        {
            if (mode is "试摆" or "标准件预览")
            {
                if (redrawTexture)
                {
                    var rendered = LimbArtGeometry.Render(item, image, CurrentTemplate());
                    using var pixels = rendered.Image;
                    canvas.Texture = ImageTexture.CreateFromImage(pixels);
                    canvas.Bounds = new Rect2(rendered.Origin, pixels.GetSize());
                    canvas.Frame = new Rect2(Vector2.Zero, rendered.Size);
                    canvas.Overflow = rendered.Message.Length != 0;
                    if (canvas.Overflow) status.Text = rendered.Message;
                }
                if (mode == "标准件预览" || canvas.Overflow) canvas.ShowFrame = true;
                if (mode == "试摆" && !canvas.ShowFrame)
                {
                    var template = CurrentTemplate();
                    var start = LimbArtGeometry.Point(template.Start);
                    var end = LimbArtGeometry.Point(template.End);
                    targets[0] ??= start;
                    targets[1] ??= end;
                    canvas.Points = targets;
                    canvas.EditingPoints = true;
                    canvas.ShowPose = true;
                    try { canvas.Pose = LimbArtGeometry.Pose(start, end, targets[0]!.Value, targets[1]!.Value); }
                    catch (InvalidDataException error) { status.Text = error.Message; canvas.HideTexture = true; }
                    if (canvas.ShowPose && canvas.Texture == null) { UpdateCanvas(); return; }
                }
            }
            else
            {
                if (redrawTexture) canvas.Texture = ImageTexture.CreateFromImage(image);
                canvas.Bounds = new Rect2(Vector2.Zero, image.GetSize());
                canvas.Frame = new Rect2(item.Canvas[0], item.Canvas[1], item.Canvas[2], item.Canvas[3]);
                canvas.ShowFrame = true;
                item.Validate();
                if (mode == "标关节" && item.Part != null)
                {
                    var keys = LimbArtGeometry.Joints(item.Part);
                    canvas.Points = [ReadPoint(keys.Start), ReadPoint(keys.End)];
                    canvas.EditingPoints = true;
                    status.Text = canvas.Points[0] == null ? "点" + keys.FirstLabel : canvas.Points[1] == null ? "点" + keys.LastLabel :
                        canvas.Points[0] == canvas.Points[1] ? "原图两点重合，请移开一个关节点。" : "拖动关节点 · 方向键微调 1 px";
                }
                else if (mode == "标关节") status.Text = "请选择部位。";
            }
            if (item.Part != null)
            {
                var labels = LimbArtGeometry.Joints(item.Part);
                canvas.Labels = [labels.FirstLabel, labels.LastLabel];
                if (pointInfo != null) pointInfo.Text = string.Join("\n", canvas.Labels.Select((label, index) =>
                    canvas.Points[index] is { } point ? $"{label}  {point.X:0.##}, {point.Y:0.##}" : label + "  未标"));
            }
        }
        catch (Exception error)
        {
            if (mode is "试摆" or "标准件预览") canvas.Texture = null;
            status.Text = error.Message;
        }
        UpdateTitle();
        canvas.QueueRedraw();
    }

    private void ApplyCrop(Rect2I area)
    {
        draft!.Canvas = [area.Position.X, area.Position.Y, area.Size.X, area.Size.Y];
        cutting = false;
        DrawProperties();
        UpdateCanvas(false);
    }

    private Vector2? ReadPoint(string key) => draft?.Anchors?.TryGetValue(key, out var point) == true &&
        point.Length == 2 ? LimbArtGeometry.Point(point) : null;

    private void MovePoint(int index, Vector2 point)
    {
        if (mode == "试摆")
        {
            targets[index] = point;
            UpdateCanvas(false);
            return;
        }
        var item = draft!;
        var keys = LimbArtGeometry.Joints(item.Part);
        point = point.Clamp(Vector2.Zero, new Vector2(item.SourceSize[0], item.SourceSize[1]));
        item.Anchors ??= new Dictionary<string, float[]>();
        item.Anchors[index == 0 ? keys.Start : keys.End] = [point.X, point.Y];
        UpdateCanvas(false);
    }

    private void FinishPointMove()
    {
        if (mode == "标关节" && dragStart != null &&
            JsonSerializer.Serialize(dragStart, ArtDraft.Json) != JsonSerializer.Serialize(draft, ArtDraft.Json))
            PushHistory(dragStart);
        dragStart = null;
    }

    private void PushHistory(ArtDraft previous)
    {
        undo.Push(previous);
        redo.Clear();
    }

    private void RestoreHistory(Stack<ArtDraft> from, Stack<ArtDraft> to)
    {
        if (!from.TryPop(out var previous) || draft == null) return;
        to.Push(draft.Copy());
        previous.Id = draft.Id;
        previous.SetPaths();
        draft = previous;
        OpenEditor("标关节");
    }

    private void SwapPoints()
    {
        var keys = LimbArtGeometry.Joints(draft!.Part);
        if (ReadPoint(keys.Start) is not { } start || ReadPoint(keys.End) is not { } end) return;
        PushHistory(draft.Copy());
        draft.Anchors![keys.Start] = [end.X, end.Y];
        draft.Anchors[keys.End] = [start.X, start.Y];
        UpdateCanvas(false);
    }

    private bool Save(bool copy)
    {
        try
        {
            if (store == null || draft == null || original == null) return false;
            var save = draft.Copy();
            if (!owned || copy) save.Id = Guid.NewGuid().ToString("N");
            revision = store.Save(save, sourceBytes, ArtPackageStore.RenderCanvas(save, original), owned && !copy ? revision : null);
            draft = save;
            owned = true;
            snapshot = JsonSerializer.Serialize(draft, ArtDraft.Json);
            GameBootstrap.ReloadAssets();
            ReloadCatalog();
            selected = catalog.Entries.FirstOrDefault(entry => entry.AuthorId == save.Id && entry.Root == store.Root);
            DrawProperties();
            UpdateTitle();
            status.Text = "已保存到 " + store.Root;
            return true;
        }
        catch (Exception error) { status.Text = error.Message; return false; }
    }

    private void Export()
    {
        try
        {
            var template = CurrentTemplate();
            var output = LimbArtGeometry.Render(draft!, original!, template);
            using var pixels = output.Image;
            if (output.Message.Length != 0) { OpenEditor("标准件预览"); return; }
            if ((!owned || Dirty) && !Save(false)) return;
            status.Text = "已导出  " + store!.Export(draft!, template, output.Png(), revision!);
        }
        catch (Exception error) { status.Text = error.Message; }
    }
}
