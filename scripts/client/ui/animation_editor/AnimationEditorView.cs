using Godot;
using Spine;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xianxia.Client.MotionEditing;
using File = System.IO.File;

namespace Xianxia.Client.UI;

/// <summary>在同一页读取 FBX、取景、生成并回看独立成品。</summary>
public partial class AnimationEditorView : Control
{
    private readonly Dictionary<string, string> outfitOverrides = new(StringComparer.Ordinal);
    private string sourceRoot = "";
    private string characterRoot = "";
    private string[] sourcePaths = [];
    private string[] clipPaths = [];
    private string? selectedPath;
    private MotionFinder finder = null!;
    private FbxMotionSource? source;
    private MotionCharacter? character;
    private GeneratedClipStore store = null!;
    private GeneratedClipStore.Entry? saved;
    private Spine.Animation? savedMotion;
    private readonly Dictionary<int, PartPose[]> poses = new();
    private Transform3D[] referenceJoints = [];
    private Vector3 referenceForward;
    private double seconds;
    private bool playing;
    private bool orbiting;
    private MotionTimeline timeline = null!;
    private AnimationPreview preview = null!;
    private Label status = null!;
    private Label cameraInfo = null!;
    private OptionButton takes = null!;

    /// <summary>打开独立的动画工具及本地来源和成品目录。</summary>
    public override void _Ready()
    {
        timeline = GetNode<MotionTimeline>("%Timeline");
        preview = GetNode<AnimationPreview>("%Preview");
        status = GetNode<Label>("%Status");
        cameraInfo = GetNode<Label>("%CameraInfo");
        takes = GetNode<OptionButton>("%Takes");
        var viewport = GetNode<TextureRect>("%Finder");
        finder = new(viewport);
        viewport.GuiInput += Orbit;
        timeline.FrameChanged += ChangeFrame;
        string root = ProjectSettings.GlobalizePath("user://AnimationEditor");
        sourceRoot = Path.Combine(root, "Sources");
        string clips = Path.Combine(root, "Clips");
        characterRoot = Path.Combine(GameBootstrap.ResolveInstallRoot(), "src", "animation", "duel");
        store = new(clips);
        var standardFile = new FileDialog
        {
            Title = "选择素材库导出的标准件描述",
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem,
            Filters = ["*.json ; 标准件 JSON"]
        };
        AddChild(standardFile);
        standardFile.FileSelected += ApplyStandard;
        GetNode<Button>("%BackHome").Pressed += GameBootstrap.OpenHome;
        GetNode<Button>("%Generate").Pressed += Generate;
        GetNode<Button>("%Play").Pressed += TogglePlay;
        GetNode<Button>("%OpenSources").Pressed += () => OS.ShellOpen(sourceRoot);
        GetNode<Button>("%Reload").Pressed += () => Guard(() =>
        {
            string? path = selectedPath;
            string? clip = source?.Take;
            RefreshSources();
            RefreshClips();
            if (path == null) return;
            if (File.Exists(path)) SelectSource(path, clip);
            else ClearSelection();
        });
        GetNode<Button>("%Sample").Pressed += () => Guard(() =>
        {
            string path = Path.Combine(sourceRoot, "SideViewSample.fbx");
            if (!File.Exists(path))
                File.Copy(Path.Combine(GameBootstrap.ResolveInstallRoot(), "src", "animation", "SideViewSample.fbx"), path);
            RefreshSources();
            SelectSource(path);
        });
        GetNode<Button>("%Standard").Pressed += () => standardFile.PopupCenteredRatio(.75f);
        GetNode<ItemList>("%Files").ItemSelected += index => Guard(() => SelectSource(sourcePaths[index]));
        GetNode<ItemList>("%Clips").ItemSelected += index => Guard(() => SelectClip(clipPaths[index]));
        takes.ItemSelected += index => Guard(() => SelectTake(takes.GetItemText((int)index)));
        Guard(() =>
        {
            Directory.CreateDirectory(sourceRoot);
            Directory.CreateDirectory(clips);
            RefreshSources();
            RefreshClips();
            UpdateControls();
        });
    }

    private void RefreshSources()
    {
        sourcePaths = Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path).Equals(".fbx", StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        var list = GetNode<ItemList>("%Files");
        list.Clear();
        foreach (string path in sourcePaths) list.AddItem(Path.GetRelativePath(sourceRoot, path));
        var empty = GetNode<Label>("%EmptySources");
        empty.Visible = sourcePaths.Length == 0;
        empty.TooltipText = sourceRoot;
    }

    private void RefreshClips()
    {
        clipPaths = store.List();
        var list = GetNode<ItemList>("%Clips");
        list.Clear();
        foreach (string path in clipPaths)
        {
            string label;
            try { label = GeneratedClipStore.Read(path).Name; }
            catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException or InvalidDataException)
            {
                label = "无法读取 · " + Path.GetFileName(path);
            }
            int row = list.AddItem(label);
            list.SetItemTooltip(row, label);
        }
        GetNode<Label>("%EmptyClips").Visible = clipPaths.Length == 0;
    }

    private void SelectSource(string path, string? take = null)
    {
        ClearSelection();
        try
        {
            source = new(path, finder.SourceHost);
            selectedPath = path;
            character = new(characterRoot, outfitOverrides);
            foreach (string name in source.Takes) takes.AddItem(name);
            int index = Math.Max(0, Array.IndexOf(source.Takes, take));
            takes.Select(index);
            GetNode<ItemList>("%Files").Select(Array.IndexOf(sourcePaths, path));
            SelectTake(source.Takes[index]);
        }
        catch (Exception error)
        {
            ClearSelection();
            throw new InvalidDataException($"{Path.GetFileName(path)}：{error.Message}", error);
        }
    }

    private void SelectTake(string take)
    {
        if (source == null) return;
        source.Select(take);
        referenceJoints = source.Sample(0);
        var shoulders = referenceJoints[4].Origin - referenceJoints[10].Origin;
        referenceForward = shoulders.Cross(Vector3.Up).Normalized();
        finder.Frame(referenceJoints);
        ResetTimeline(source.LastFrame);
        status.Text = $"{Path.GetFileName(selectedPath)} · {take}";
        Display();
    }

    private void SelectClip(string path)
    {
        ClearSelection();
        try
        {
            var entry = GeneratedClipStore.Read(path);
            var (skeleton, animation) = SpineClipWriter.Open(path, entry.Track);
            preview.Result = skeleton;
            savedMotion = animation;
            saved = entry;
            GetNode<ItemList>("%Clips").Select(Array.IndexOf(clipPaths, path));
            ResetTimeline(entry.Times.Length - 1);
            status.Text = entry.Name;
            Display();
        }
        catch (Exception error)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)}：{error.Message}", error);
        }
    }

    private void ClearSelection()
    {
        playing = orbiting = false;
        if (source != null)
        {
            finder.SourceHost.RemoveChild(source.Root);
            source.Root.QueueFree();
        }
        source = null;
        selectedPath = null;
        saved = null;
        savedMotion = null;
        preview.Result = null;
        preview.Character = null;
        preview.Pose = null;
        preview.QueueRedraw();
        takes.Clear();
        finder.Hide();
        GetNode<ItemList>("%Clips").DeselectAll();
        GetNode<ItemList>("%Files").DeselectAll();
        ResetTimeline(0);
    }

    private void ResetTimeline(int last)
    {
        playing = false;
        seconds = 0;
        timeline.Current = timeline.Start = 0;
        timeline.Last = timeline.End = last;
        poses.Clear();
        UpdateControls();
    }

    private void ChangeFrame(int handle, int frame)
    {
        if (handle == 1) timeline.Start = Math.Clamp(frame, 0, timeline.End);
        else if (handle == 2) timeline.End = Math.Clamp(frame, timeline.Start, timeline.Last);
        else
        {
            playing = false;
            timeline.Current = Math.Clamp(frame, 0, timeline.Last);
            seconds = TimeOf(timeline.Current);
            Display();
        }
        UpdateControls();
    }

    private double TimeOf(int frame) => source?.TimeOf(frame) ?? saved?.Times[frame] ?? 0;

    private void TogglePlay()
    {
        if (!timeline.Available || timeline.Last == 0) return;
        if (!playing && seconds >= TimeOf(timeline.Last)) seconds = 0;
        playing = !playing;
        UpdateControls();
    }

    /// <summary>两个预览只读取这一播放时钟。</summary>
    public override void _Process(double delta)
    {
        if (!playing) return;
        seconds = Math.Min(seconds + delta, TimeOf(timeline.Last));
        if (seconds >= TimeOf(timeline.Last)) playing = false;
        Display();
    }

    private void Display()
    {
        int next = timeline.Last;
        if (source != null)
        {
            next = Math.Min(timeline.Last, (int)Math.Ceiling(seconds * source.Rate - 0.00001));
            int previous = Math.Max(0, next - 1);
            var joints = source.Sample(seconds);
            finder.Show(joints);
            float alpha = next == previous ? 0 : (float)((seconds - TimeOf(previous)) / (TimeOf(next) - TimeOf(previous)));
            preview.Character = character;
            if (alpha >= .99999f || next == previous)
                preview.Pose = PoseAt(next, joints);
            else
            {
                var a = PoseAt(previous);
                var b = PoseAt(next);
                preview.Pose = a.Select((pose, i) => pose.Interpolate(b[i], alpha)).ToArray();
            }
        }
        else if (preview.Result is { } result && savedMotion != null && saved != null)
        {
            next = Array.BinarySearch(saved.Times, seconds);
            if (next < 0) next = Math.Min(timeline.Last, ~next);
            result.SetToSetupPose();
            savedMotion.Apply(result, -1, (float)seconds, false, null, 1, MixBlend.Setup, MixDirection.In);
            result.UpdateWorldTransform(Skeleton.Physics.None);
        }
        timeline.Current = next > 0 && TimeOf(next) > seconds + 0.000001 ? next - 1 : next;
        preview.QueueRedraw();
        UpdateControls();
    }

    private PartPose[] PoseAt(int frame, Transform3D[]? sampled = null)
    {
        if (poses.TryGetValue(frame, out var cached)) return cached;
        var motion = source!;
        var joints = sampled ?? motion.Sample(TimeOf(frame));
        var points = ProjectedPose.Project(finder.Camera, joints);
        float scale = finder.BaseSize / finder.OrbitSize;
        var result = new PartPose[character!.Parts.Length];
        for (int i = 0; i < result.Length; i++)
        {
            var part = character.Parts[i];
            float angle = part.AimRest;
            if (part.Aim >= 0)
            {
                var direction = points[part.Aim] - points[part.Joint];
                // 端点重合时以源帧顺序定位有效方向，跳帧与播放使用相同结果。
                if (direction.LengthSquared() < 0.000001f)
                {
                    for (int candidate = frame - 1; candidate >= 0 && direction.LengthSquared() < 0.000001f; candidate--)
                    {
                        var neighbor = ProjectedPose.Project(finder.Camera, motion.Sample(TimeOf(candidate)));
                        direction = neighbor[part.Aim] - neighbor[part.Joint];
                    }
                    for (int candidate = frame + 1; candidate <= timeline.Last && direction.LengthSquared() < 0.000001f; candidate++)
                    {
                        var neighbor = ProjectedPose.Project(finder.Camera, motion.Sample(TimeOf(candidate)));
                        direction = neighbor[part.Aim] - neighbor[part.Joint];
                    }
                }
                if (direction.LengthSquared() >= 0.000001f) angle = direction.Angle();
            }
            var pose = ProjectedPose.Place(part, points, scale, angle);
            if (part.Joint is 6 or 9 or 12 or 15)
            {
                // 用腕踝自身的转动确定朝向，手掌和鞋不继承上游肢段的拉伸。
                var initial = referenceJoints[part.Joint].Basis.Orthonormalized();
                var current = joints[part.Joint].Basis.Orthonormalized();
                var position = joints[part.Joint].Origin;
                var before = finder.Camera.UnprojectPosition(position + referenceForward) - pose.Position;
                var after = finder.Camera.UnprojectPosition(position + current * initial.Inverse() * referenceForward) - pose.Position;
                if (before.LengthSquared() > .01f && after.LengthSquared() > .01f)
                    pose = pose with { Angle = before.AngleTo(after) };
            }
            result[i] = pose;
        }
        poses.Add(frame, result);
        return result;
    }

    private void Orbit(InputEvent input)
    {
        if (source == null) return;
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                orbiting = button.Pressed;
                return;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                float ratio = wheel.ButtonIndex == MouseButton.WheelUp ? .9f : 1f / .9f;
                finder.OrbitSize = Mathf.Clamp(finder.OrbitSize * ratio, finder.BaseSize * .25f, finder.BaseSize * 4);
                break;
            case InputEventMouseMotion motion when orbiting:
                finder.Yaw = Mathf.Wrap(finder.Yaw - motion.Relative.X * .55f, -180, 180);
                finder.Pitch = Mathf.Clamp(finder.Pitch + motion.Relative.Y * .45f, -80, 80);
                break;
            default:
                return;
        }
        finder.PositionCamera();
        poses.Clear();
        Display();
    }

    private void ApplyStandard(string path) => Guard(() =>
    {
        string slot = MotionCharacter.SlotOf(path);
        var replacements = new Dictionary<string, string>(outfitOverrides) { [slot] = path };
        var updated = new MotionCharacter(characterRoot, replacements);
        outfitOverrides[slot] = path;
        character = updated;
        poses.Clear();
        Display();
        status.Text = $"已替换 · {Path.GetFileName(path)}";
    });

    private void Generate() => Guard(() =>
    {
        if (source == null || character == null) return;
        int[] frames = Enumerable.Range(timeline.Start, timeline.End - timeline.Start + 1).ToArray();
        double start = TimeOf(frames[0]);
        var times = frames.Select(frame => TimeOf(frame) - start).ToArray();
        var baked = frames.Select(frame => PoseAt(frame)).ToArray();
        var entry = store.Save($"{source.Take} · {timeline.Start}–{timeline.End} · {finder.Yaw:0.#}° / {finder.Pitch:0.#}° · {Path.GetFileNameWithoutExtension(selectedPath)}",
            source.Rate, times, character, baked);
        RefreshClips();
        Display();
        status.Text = $"已生成 · {entry.Name}";
    });

    private void UpdateControls()
    {
        timeline.ShowRange = source != null;
        timeline.Available = source != null || saved != null;
        timeline.QueueRedraw();
        var play = GetNode<Button>("%Play");
        play.Disabled = !timeline.Available || timeline.Last == 0;
        play.Text = playing ? "暂停" : "播放";
        GetNode<Button>("%Generate").Disabled = source == null;
        GetNode<Button>("%Standard").Disabled = source == null;
        GetNode<Label>("%PreviewHint").Visible = !timeline.Available;
        GetNode<Label>("%FinderHint").Text = source != null ? "拖动转镜头 · 滚轮缩放" : "选中来源后取景";
        takes.Visible = source != null && takes.ItemCount > 1;
        GetNode<Label>("%FrameInfo").Text = timeline.Available
            ? $"帧 {timeline.Current} / {timeline.Last}   ·   {source?.Rate ?? saved!.Rate:0.##} 帧/秒" : "—";
        GetNode<Label>("%RangeInfo").Text = source != null ? $"选段 {timeline.Start}–{timeline.End}" : "";
        cameraInfo.Text = source != null ? $"水平 {finder.Yaw:0}°   俯仰 {finder.Pitch:0}°   取景 {finder.BaseSize / finder.OrbitSize:0.00}×" : "";
        cameraInfo.Visible = source != null;
    }

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception error)
        {
            status.Text = error.Message;
            status.TooltipText = error.Message;
            GD.PushWarning(error.ToString());
            UpdateControls();
        }
    }
}
