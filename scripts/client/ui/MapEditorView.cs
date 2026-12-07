using System;
using Godot;
using Xianxia.Client.UI.Landmarks;
using Xianxia.Client.UI.Regions;

namespace Xianxia.Client.UI;

/// <summary>在同一个窗口内保留区域和地标的编辑工作区。</summary>
public partial class MapEditorView : Control
{
    private VBoxContainer workspace = null!;
    private HBoxContainer actions = null!;
    private HBoxContainer? regionActions;
    private HBoxContainer? landmarkActions;
    private RegionEditorView? region;
    private LandmarkEditorView? landmark;
    private Button home = null!;
    private Button regionMode = null!;
    private Button landmarkMode = null!;
    private ConfirmationDialog confirmExit = null!;
    private Action? afterConfirm;
    private bool showingLandmarks;
    private bool autoAcceptQuit;

    /// <summary>连接模式切换，并统一处理返回首页和窗口关闭。</summary>
    public override void _Ready()
    {
        workspace = GetNode<VBoxContainer>("%Workspace");
        actions = GetNode<HBoxContainer>("%Actions");
        home = GetNode<Button>("%ReturnHome");
        regionMode = GetNode<Button>("%RegionMode");
        landmarkMode = GetNode<Button>("%LandmarkMode");
        confirmExit = GetNode<ConfirmationDialog>("%ConfirmExit");
        confirmExit.GetLabel().ThemeTypeVariation = "EditorStatusText";
        home.Pressed += () => RequestExit(GameBootstrap.OpenHome);
        regionMode.Pressed += () => ShowMode(false);
        landmarkMode.Pressed += () => ShowMode(true);
        confirmExit.Confirmed += () =>
        {
            var next = afterConfirm;
            afterConfirm = null;
            next?.Invoke();
        };
        confirmExit.Canceled += () => afterConfirm = null;
        autoAcceptQuit = GetTree().AutoAcceptQuit;
        GetTree().AutoAcceptQuit = false;
        GetWindow().CloseRequested += CloseWindow;
        ShowMode(GameBootstrap.CurrentMode == ClientHostMode.LandmarkEditor);
    }

    /// <summary>恢复应用原有的窗口关闭行为。</summary>
    public override void _ExitTree()
    {
        GetWindow().CloseRequested -= CloseWindow;
        GetTree().AutoAcceptQuit = autoAcceptQuit;
    }

    private void ShowMode(bool useLandmarks)
    {
        if (landmark?.IsSaving == true) return;
        showingLandmarks = useLandmarks;

        // 首次进入才加载。之后保留节点，让草稿、撤销历史和画布视角随工作区一起保留。
        if (useLandmarks && landmark == null)
        {
            landmark = GD.Load<PackedScene>(GameBootstrap.LandmarkEditorScene).Instantiate<LandmarkEditorView>();
            workspace.AddChild(landmark);
            landmarkActions = new HBoxContainer();
            actions.AddChild(landmarkActions);
            landmark.StateChanged += RefreshHeader;
            landmark.CatalogSaved += catalog => region?.RefreshLandMarkDefinitions(catalog);
            landmark.Initialize(landmarkActions, Theme);
        }
        else if (!useLandmarks && region == null)
        {
            region = GD.Load<PackedScene>(GameBootstrap.RegionEditorScene).Instantiate<RegionEditorView>();
            workspace.AddChild(region);
            regionActions = new HBoxContainer();
            regionActions.AddThemeConstantOverride("separation", 6);
            actions.AddChild(regionActions);
            region.StateChanged += RefreshHeader;
            region.Initialize(regionActions);
        }

        if (region != null) region.Visible = regionActions!.Visible = !useLandmarks;
        if (landmark != null) landmark.Visible = landmarkActions!.Visible = useLandmarks;
        RefreshHeader();
    }

    private void RefreshHeader()
    {
        regionMode.ThemeTypeVariation = showingLandmarks ? "" : "SelectedButton";
        landmarkMode.ThemeTypeVariation = showingLandmarks ? "SelectedButton" : "";
        regionMode.Text = region?.HasChanges == true ? "区域编排 *" : "区域编排";
        landmarkMode.Text = landmark?.HasChanges == true ? "地标定义 *" : "地标定义";
        home.Disabled = regionMode.Disabled = landmarkMode.Disabled = landmark?.IsSaving == true;
    }

    private void CloseWindow() => RequestExit(() => GetTree().Quit());

    private void RequestExit(Action next)
    {
        if (landmark?.IsSaving == true || confirmExit.Visible) return;
        bool regionDirty = region?.HasChanges == true;
        bool landmarkDirty = landmark?.HasChanges == true;
        if (!regionDirty && !landmarkDirty)
        {
            next();
            return;
        }
        string mode = regionDirty && landmarkDirty ? "区域编排和地标定义" : regionDirty ? "区域编排" : "地标定义";
        confirmExit.DialogText = $"{mode}有未保存的修改。放弃修改并离开？";
        afterConfirm = next;
        confirmExit.PopupCentered();
    }
}
