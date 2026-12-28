using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.ArtLibrary;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI.ArtLibrary;

/// <summary>从游戏首页验证素材场景和可独立搬运的标准件数据。</summary>
internal static class ArtLibraryCheck
{
    internal static async Task Run(SceneTree tree, string directory)
    {
        try
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            var home = tree.CurrentScene;
            Require(home.SceneFilePath == GameBootstrap.HomeScene && GameDataMgr.Instance == null, "测试首页不应创建世界。");
            home.GetNode<Button>("%ArtLibrary").EmitSignal(BaseButton.SignalName.Pressed);
            await tree.ToSignal(tree, SceneTree.SignalName.SceneChanged);
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            var view = tree.CurrentScene;
            Require(view is ArtLibraryView, "素材库未在同一窗口打开。");
            var search = view.GetNode<LineEdit>("%Search");
            var library = view.GetNode<HFlowContainer>("%Tiles");
            // 用途说明里也可能提到山门，正式地标必须能单独按名称与公开地址定位。
            const string gateAddress = "landmarks/building_sect_gate.png";
            void Search(string query)
            {
                search.Text = query;
                search.EmitSignal(LineEdit.SignalName.TextChanged, query);
            }
            Button Gate() => library.GetChildren().OfType<Button>().Single(button =>
                button.GetChild<VBoxContainer>(0).GetChildren().OfType<Label>().Single().Text == "宗门山门");
            string[] Results() => library.GetChildren().OfType<Button>().Select(button => button.TooltipText).ToArray();
            var all = Results();
            var matches = all.Where(label => label.Contains("山门")).ToArray();
            Search(gateAddress);
            Require(library.GetChildCount() == 1 && Gate().Visible, "按完整地标地址应只找到宗门山门。");
            Search("山门");
            Require(matches.Length > 0 && matches.Length < all.Length && Results().SequenceEqual(matches),
                "按名称和用途搜索山门，应完整列出匹配项并过滤无关素材。");
            Gate().EmitSignal(BaseButton.SignalName.Pressed);
            var properties = view.GetNode<VBoxContainer>("%Properties");
            Require(properties.GetChildren().OfType<Label>().Any(label => label.Text == gateAddress),
                "山门应对应宗门山门的独立原图。");
            using var gate = GameBootstrap.Assets.Texture(gateAddress)!.GetImage();
            gate.Convert(Image.Format.Rgba8);
            properties.GetChildren().OfType<Button>().Single().EmitSignal(BaseButton.SignalName.Pressed);
            var canvas = view.GetNode<ArtImageCanvas>("%Canvas");
            Require(canvas.Visible && canvas.Bounds.Size == (Vector2)gate.GetSize(), "选中的地标未按原图尺寸进入图片编辑。");
            if (OS.GetCmdlineUserArgs().Any(argument => argument.StartsWith("--art-author-package=", StringComparison.Ordinal)))
            {
                var panel = view.GetNode<VBoxContainer>("%Properties");
                var name = panel.GetChildren().OfType<LineEdit>().Single();
                name.Text = "裁切验收件 " + Guid.NewGuid().ToString("N");
                name.EmitSignal(LineEdit.SignalName.TextChanged, name.Text);
                var fields = panel.GetChildren().OfType<HBoxContainer>().Select(row => row.GetChildren().OfType<SpinBox>().Single()).ToArray();
                fields[0].Value = -8;
                fields[1].Value = 4;
                var expected = gate.GetSize() + new Vector2I(-8, 4);
                Require(canvas.Frame == new Rect2(8, -4, expected.X, expected.Y), "裁去左边 8 像素并在上方增加 4 像素留白后，预览边界错误。");
                view.GetNode<Button>("%Save").EmitSignal(BaseButton.SignalName.Pressed);
                var writer = new ArtPackageStore(ClientAssets.AuthorRoot);
                var record = Directory.EnumerateFiles(writer.Resolve("authoring"), "*.json")
                    .Select(file => JsonSerializer.Deserialize<ArtDraft>(File.ReadAllBytes(file), ArtDraft.Json)!)
                    .Single(item => item.Name == name.Text);
                using var result = new Image();
                Require(result.LoadPngFromBuffer(File.ReadAllBytes(writer.Resolve(record.Image))) == Error.Ok &&
                    result.GetSize() == expected && result.GetPixel(0, 0).A == 0 &&
                    record.SourceSize.SequenceEqual(new[] { gate.GetWidth(), gate.GetHeight() }) &&
                    record.Canvas.SequenceEqual(new[] { 8, -4, expected.X, expected.Y }),
                    "地标副本的尺寸和透明留白未随编辑保存。");
                result.Convert(Image.Format.Rgba8);
                using var retained = gate.GetRegion(new Rect2I(8, 0, expected.X, gate.GetHeight()));
                using var written = result.GetRegion(new Rect2I(0, 4, expected.X, gate.GetHeight()));
                using var margin = result.GetRegion(new Rect2I(0, 0, expected.X, 4));
                Require(!margin.GetUsedRect().HasArea() && retained.GetData().SequenceEqual(written.GetData()),
                    "地标副本应完整保留裁切区域的像素，新增的四行全部透明。");
                Require(writer.Open(record.Id).Draft.Id == record.Id, "重开后应保留地标副本 ID。");
                var propertyName = panel.GetChildren().OfType<LineEdit>().Single();
                propertyName.EmitSignal(LineEdit.SignalName.TextChanged, name.Text + " 更新");
                view.GetNode<Button>("%Back").EmitSignal(BaseButton.SignalName.Pressed);
                var confirm = view.GetChildren().OfType<ConfirmationDialog>().Single(dialog => dialog is not FileDialog);
                using (var packageLock = new FileStream(writer.Resolve(".art-library.lock"), FileMode.Open, System.IO.FileAccess.Read, FileShare.None))
                {
                    confirm.EmitSignal(AcceptDialog.SignalName.Confirmed);
                    Require(view.GetNode<ArtImageCanvas>("%Canvas").Visible && !string.IsNullOrWhiteSpace(confirm.DialogText),
                        "写盘失败应停在当前草稿。");
                }
                confirm.EmitSignal(AcceptDialog.SignalName.Confirmed);
                Require(writer.Open(record.Id).Draft.Name.EndsWith(" 更新", StringComparison.Ordinal),
                    "解除写入阻碍后应可保存原记录。");

            }
            view.GetNode<Button>("%Back").EmitSignal(BaseButton.SignalName.Pressed);
            Require(search.Visible && search.Text == "山门" && Results().SequenceEqual(matches) && Gate().Visible,
                "回库后搜索状态未恢复。");
            view.GetNode<Button>("%Home").EmitSignal(BaseButton.SignalName.Pressed);
            await tree.ToSignal(tree, SceneTree.SignalName.SceneChanged);

            var output = new ArtPackageStore(directory);
            using var original = new Image();
            byte[] bytes = SleeveFixture();
            Require(original.LoadPngFromBuffer(bytes) == Error.Ok, "无法打开斜袖入口。");
            original.Convert(Image.Format.Rgba8);
            var draft = new ArtDraft
            {
                Id = "example.sleeve", Name = "斜袖", Category = "角色", Part = "forearm", Side = "right",
                SourceSize = [80, 96], Canvas = [0, 0, 80, 96], TemplateId = "example.forearm.v1",
                Anchors = new Dictionary<string, float[]> { ["wrist"] = [40, 60], ["elbow"] = [10, 20] }
            };
            var template = new ArtTemplate("example.forearm.v1", "forearm", [160, 96], [28, 48], [128, 48]);
            byte[] image = ArtPackageStore.RenderCanvas(draft, original);
            string revision = output.Save(draft, bytes, image, File.Exists(output.Resolve("authoring/example.sleeve.json")) ?
                output.Open(draft.Id).Revision : null);
            if (!File.Exists(output.Resolve("templates/example.forearm.v1.json"))) output.SaveTemplate(template);
            var first = LimbArtGeometry.Render(draft, original, template);
            using var firstPixels = first.Image;
            string description = output.Export(draft, template, first.Png(), revision);
            var (reopened, source, reread) = new ArtPackageStore(directory).Open(draft.Id);
            Require(reread == revision && source.SequenceEqual(bytes) &&
                reopened.Anchors!["elbow"].SequenceEqual(new float[] { 10, 20 }), "重开后原图或标定不一致。");
            var second = LimbArtGeometry.Render(reopened, original, template);
            using var secondPixels = second.Image;
            Require(first.Png().SequenceEqual(second.Png()), "重导标准 PNG 结果不同。");

            // 只从标准描述读关节，核对整个带袖口的贴图在两种目标上的变形。
            using var json = JsonDocument.Parse(File.ReadAllBytes(description));
            var data = json.RootElement;
            var anchors = data.GetProperty("anchors");
            Vector2 Read(string key) => new(anchors.GetProperty(key)[0].GetSingle(), anchors.GetProperty(key)[1].GetSingle());
            var start = Read("elbow");
            var end = Read("wrist");
            var standard = LimbArtGeometry.StandardTransform(reopened, template);
            Near(standard * new Vector2(10, 20), start);
            Near(standard * new Vector2(40, 60), end);
            Near(standard * new Vector2(43, 64), new Vector2(138, 48));
            var p = new Vector2(20, 30);
            foreach (var axis in new[] { Vector2.Right, Vector2.Down })
            {
                var q = p + axis * 60;
                var pose = LimbArtGeometry.Pose(start, end, p, q);
                Near(pose * start, p);
                Near(pose * end, q);
                Near(pose * (end + new Vector2(10, 0)), q + axis * 6);
                Require(Mathf.IsEqualApprox((pose * (end + new Vector2(0, 12))).DistanceTo(pose * (end - new Vector2(0, 12))), 24),
                    "垂直宽度应保持 24。");
            }
            using var png = new Image();
            Require(png.LoadPngFromBuffer(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(description)!, data.GetProperty("image").GetString()!))) == Error.Ok &&
                png.GetSize() == new Vector2I(160, 96), "独立标准 PNG 无法读取。");
            var small = LimbArtGeometry.Render(draft, original, template with { Size = [130, 96] });
            using var smallPixels = small.Image;
            Require(small.Overflow[2] > 0 && small.Message.Contains("右侧"), "超边应指出右侧。");
            var trimmed = draft.Copy();
            trimmed.Canvas = [8, -4, 72, 100];
            using var cropped = new Image();
            Require(cropped.LoadPngFromBuffer(ArtPackageStore.RenderCanvas(trimmed, original)) == Error.Ok &&
                cropped.GetSize() == new Vector2I(72, 100) && cropped.GetPixel(2, 24) == original.GetPixel(10, 20), "裁切及留白坐标错误。");
            try { output.Save(reopened, bytes, image, "obsolete-revision"); throw new InvalidOperationException("旧版本应被拦截。"); }
            catch (IOException) { }
            string imagePath = output.Resolve(draft.Image);
            using (var locked = new FileStream(imagePath, FileMode.Open, System.IO.FileAccess.Read, FileShare.Read))
            {
                try
                {
                    var changedDraft = reopened.Copy();
                    changedDraft.Name = "写入受阻";
                    output.Save(changedDraft, bytes, first.Png(), revision);
                    throw new InvalidOperationException("结果图片写入受阻时应回滚。");
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            Require(output.Open(draft.Id).Revision == revision && File.ReadAllBytes(imagePath).SequenceEqual(image),
                "写入失败应保留全套旧版。");

            // 模拟进程在替换第一个目标后退出，下一次打开应恢复上一次完整版本。
            string work = output.Resolve(".art-transaction");
            Directory.CreateDirectory(work);
            var changed = new[] { draft.Image, $"authoring/{draft.Id}.json" };
            File.Copy(output.Resolve(changed[0]), Path.Combine(work, "0.old"));
            File.Copy(output.Resolve(changed[1]), Path.Combine(work, "1.old"));
            File.WriteAllBytes(Path.Combine(work, "pending.json"), JsonSerializer.SerializeToUtf8Bytes(changed));
            File.WriteAllText(output.Resolve(changed[0]), "中断时的错误版本");
            var recovered = new ArtPackageStore(directory);
            Require(File.ReadAllBytes(recovered.Resolve(draft.Image)).SequenceEqual(image) &&
                recovered.Open(draft.Id).Revision == revision, "中断后应恢复原图和记录。");

            var duplicate = draft.Copy();
            duplicate.Anchors!["wrist"] = [10, 20];
            try { LimbArtGeometry.StandardTransform(duplicate, template); throw new InvalidOperationException("重合点必须提示。"); }
            catch (InvalidDataException error) { Require(error.Message.Contains("重合"), "应区分原图重合点。"); }
            duplicate.Anchors.Remove("wrist");
            try { LimbArtGeometry.StandardTransform(duplicate, template); throw new InvalidOperationException("缺腕点必须提示。"); }
            catch (InvalidDataException error) { Require(error.Message.Contains("腕"), "应提示补腕点。"); }
            string[] terrain = ["terrain/tiles/river.png", "terrain/tiles/river_1.png", "terrain/tiles/ocean.png", "terrain/tiles/lake.png"];
            Require(terrain.All(address => GameBootstrap.Assets.Texture(address) != null), "关键地形单图必须可载入。");
            Require(GameBootstrap.Assets.Texture("art/exploration/terrain3d/forest_leaf.webp") != null, "随包 WebP 必须可载入。");
            const string plain = "terrain/tiles/plain.png";
            var assets = GameBootstrap.Assets;
            // 位置 (0,0) 选第一个变体，邻格 (0,1) 选第二个，Mod 可只覆盖其一。
            var firstTile = assets.Terrain.Resolve("plain", plain, new TileId(0, 0));
            var secondTile = assets.Terrain.Resolve("plain", plain, new TileId(0, 1));
            Require(ReferenceEquals(firstTile?.Texture, assets.Texture("terrain/tiles/plain_1.png")) &&
                ReferenceEquals(secondTile?.Texture, assets.Texture("terrain/tiles/plain_2.png")) &&
                firstTile?.Texture != secondTile?.Texture, "地形变体应按位置分别读取。");
            if (assets.Catalog.Find("terrain/tiles/plain_1.png").FirstOrDefault()?.SourceId == "test-parts")
                Require(firstTile?.Texture.GetSize() == new Vector2(32, 32) &&
                    secondTile?.Texture.GetSize() != new Vector2(32, 32), "单件 Mod 覆盖应只改变对应变体。");

            var wardrobe = assets.Appearance(GameBootstrap.ResolveDataRoot());
            if (wardrobe.Find("male", "robe/elbowBack/art-library-test") is { } sleeve)
            {
                var selected = wardrobe.Resolve("male", new Dictionary<string, string>
                {
                    ["robe"] = "robe/violet", ["elbowBack"] = sleeve.Address, ["elbowFront"] = "robe/elbowFront/jade"
                }, 25);
                using var actor = DuelSpineActor.Rent("male") ?? throw new InvalidOperationException("未装配男女骨架。");
                actor.Instance.Equip(BattleActorLook.FromData(selected)!, wardrobe);
                actor.Instance.Sample("Strike", .10f);
                Require(actor.Instance.SlotArtwork("elbowBack") == sleeve.Attachments[0].Image &&
                    actor.Instance.SlotArtwork("elbowFront") == "paint_elbowFront_jade" &&
                    actor.Instance.SlotArtwork("robe") == "paint_robe_violet", "单独换右袖时，左袖与衣身应保留指定款。");
            }

            if (OS.GetCmdlineUserArgs().Any(argument => argument.StartsWith("--art-author-package=", StringComparison.Ordinal)))
            {
                var writer = new ArtPackageStore(ClientAssets.AuthorRoot);
                if (!File.Exists(writer.Resolve("templates/example.forearm.v1.json"))) writer.SaveTemplate(template);
                string external = output.Resolve(Guid.NewGuid().ToString("N") + ".png");
                File.WriteAllBytes(external, bytes);
                tree.CurrentScene.GetNode<Button>("%ArtLibrary").EmitSignal(BaseButton.SignalName.Pressed);
                await tree.ToSignal(tree, SceneTree.SignalName.SceneChanged);
                var editor = tree.CurrentScene;
                editor.GetChildren().OfType<FileDialog>().Single().EmitSignal(FileDialog.SignalName.FileSelected, external);
                var toolbar = editor.GetNode<HFlowContainer>("%Mode");
                void Click(string text) => toolbar.GetChildren().OfType<Button>().Single(button => button.Text == text)
                    .EmitSignal(BaseButton.SignalName.Pressed);
                Click("标定为角色部件");
                var panel = editor.GetNode<VBoxContainer>("%Properties");
                panel.GetChildren().OfType<OptionButton>().First().EmitSignal(OptionButton.SignalName.ItemSelected, 4);
                var choices = panel.GetChildren().OfType<OptionButton>().Last();
                int choice = Enumerable.Range(0, choices.ItemCount).Single(index => choices.GetItemText(index) == template.Id);
                choices.EmitSignal(OptionButton.SignalName.ItemSelected, choice);
                var drawing = editor.GetNode<ArtImageCanvas>("%Canvas");
                drawing.MovePoint!(0, new Vector2(10, 20));
                drawing.MovePoint!(1, new Vector2(40, 60));
                Click("试摆");
                drawing.MovePoint!(1, new Vector2(88, 48));
                Near(drawing.Pose * end, new Vector2(88, 48));
                drawing.MovePoint!(1, new Vector2(28, 108));
                Near(drawing.Pose * end, new Vector2(28, 108));
                Near(drawing.Pose * new Vector2(138, 48), new Vector2(28, 114));
                panel.GetNode<Button>("ExportStandard").EmitSignal(BaseButton.SignalName.Pressed);
                string message = editor.GetNode<Label>("%Status").Text;
                Require(message.StartsWith("已导出  ", StringComparison.Ordinal), message);
                var standardPath = message["已导出  ".Length..];
                using var saved = JsonDocument.Parse(File.ReadAllBytes(standardPath));
                string id = saved.RootElement.GetProperty("id").GetString()!;
                File.Delete(external);
                var edited = new ArtPackageStore(writer.Root).Open(id);
                Require(edited.Source.SequenceEqual(bytes) && edited.Draft.Anchors!["wrist"].SequenceEqual(new float[] { 40, 60 }),
                    "离开包外原图后，作者包仍应可重开。");
                Require(File.ReadAllText(standardPath).Contains(template.Id, StringComparison.Ordinal), "标准描述应带本次模板。");
            }
            GD.Print("[ArtLibraryCheck] 首页导航、原图坐标、裁切、覆盖冲突、标准件往返和横竖试摆通过。");
            tree.Quit();
        }
        catch (Exception error) { GD.PushError(error.ToString()); tree.Quit(1); }
    }

    // 测试图固定以 (10,20) 为肘、(40,60) 为腕。袖口越过腕点，以验证缩窄模板时确实从右侧溢出。
    private static byte[] SleeveFixture()
    {
        using var image = Image.CreateEmpty(80, 96, false, Image.Format.Rgba8);
        for (int y = 0; y < 96; y++)
        for (int x = 0; x < 80; x++)
        {
            int along = (x - 10) * 3 + (y - 20) * 4;
            int across = (y - 20) * 3 - (x - 10) * 4;
            if (along is < -15 or > 280 || Math.Abs(across) > (along >= 230 ? 45 : 27)) continue;
            image.SetPixel(x, y, along >= 230 ? Colors.Gold : across > 0 ? Colors.Teal : Colors.SteelBlue);
        }
        return image.SavePngToBuffer();
    }

    private static void Near(Vector2 actual, Vector2 expected) =>
        Require(actual.DistanceTo(expected) < .001f, $"实际点 {actual}，预计 {expected}。");

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
