using Godot;
using System;
using System.IO;
using System.Linq;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Xianxia.Client.Exploration;

namespace Xianxia.Client;

public enum ClientHostMode { World, Observer, TemplateEditor, CoreSmokeTest, Exploration, TestHome, ObserverWorker, Exploration3D, LandmarkEditor, RegionEditor, TcaEditor, MapEditor, AnimationEditor, ArtLibrary, Recruitment, NewGame }

/// <summary>Godot 宿主：加载核心 DLL，驱动世界并在退出时释放资源。</summary>
public partial class GameBootstrap : Node
{
    public const string ExplorationScene = "res://scenes/exploration/exploration_view.tscn";
    /// <summary>独立的三维探索场景。</summary>
    public const string Exploration3DScene = "res://scenes/exploration/exploration_world_3d.tscn";
    public const string HomeScene = "res://scenes/home/test_home.tscn";
    public const string TemplateScene = "res://scenes/templates/character_template_editor.tscn";
    /// <summary>地图编辑器的地标定义工作区。</summary>
    public const string LandmarkEditorScene = "res://scenes/landmarks/landmark_editor.tscn";
    /// <summary>地图编辑器的区域编排工作区。</summary>
    public const string RegionEditorScene = "res://scenes/regions/region_editor.tscn";
    /// <summary>容纳区域编排与地标定义的地图编辑器场景。</summary>
    public const string MapEditorScene = "res://scenes/map_editor.tscn";
    /// <summary>从首页打开的独立 TCA 制卡工作台。</summary>
    public const string TcaEditorScene = "res://scenes/tca/tca_editor.tscn";
    /// <summary>从首页打开的人形 FBX 动作制作工具。</summary>
    public const string AnimationEditorScene = "res://scenes/animation_editor/animation_editor.tscn";
    /// <summary>独立的游戏美术素材库。</summary>
    public const string ArtLibraryScene = "res://scenes/artlibrary/asset_library.tscn";
    private static GameBootstrap? _instance;
    private readonly ClientAssetPool _assetInstances = new();
    private readonly ClientAssets assets = new();
    private ExplorationSession? loadedGame;
    private bool _changingScene;
    private bool _running;
    private bool _ownsWorld;
    public static ClientHostMode CurrentMode { get; private set; }
    internal static ExplorationSession? CurrentGame { get; private set; }

    /// <summary>随 Autoload 宿主常驻，在当前 Godot 进程内跨场景共享。</summary>
    internal static ClientAssetPool AssetInstances => (_instance ?? throw new InvalidOperationException("Godot 宿主尚未初始化。"))
        ._assetInstances;

    internal static ClientAssets Assets => (_instance ?? throw new InvalidOperationException("Godot 宿主尚未初始化。")).assets;

    internal static void ReloadAssets() => Assets.Preload(
        ResolveInstallRoot(), OS.GetCmdlineUserArgs());

    internal static string ResolveInstallRoot() => OS.HasFeature("editor") ? ProjectSettings.GlobalizePath("res://")
        : Path.GetDirectoryName(OS.GetExecutablePath()) ?? throw new InvalidOperationException("无法定位游戏安装目录。");

    // 各世界宿主共用数据根目录规则；Godot 可从内存加载程序集，无法依赖 Assembly.Location。
    internal static string ResolveDataRoot() => OS.HasFeature("editor")
        ? ProjectSettings.GlobalizePath("res://UnityWorld")
        : Path.GetDirectoryName(OS.GetExecutablePath()) ?? throw new InvalidOperationException("无法定位游戏数据根目录。");

    internal static string SaveDirectory => ProjectSettings.GlobalizePath("user://Saves");

    /// <summary>Explicit mode first, actual requested scene next, project default only as the final fallback.</summary>
    public static ClientHostMode ResolveHostMode(string[] userArgs, string[] engineArgs, string? currentScene, string? defaultScene)
    {
        if (userArgs.Contains("--core-smoke-test")) return ClientHostMode.CoreSmokeTest;
        if (userArgs.Any(a => a.StartsWith("--observer-worker=", StringComparison.Ordinal))) return ClientHostMode.ObserverWorker;
        bool editor = userArgs.Contains("--template-editor") || userArgs.Contains("--character-template-editor");
        bool landmarks = userArgs.Contains("--landmark-editor");
        bool regions = userArgs.Contains("--region-editor");
        bool artLibrary = userArgs.Contains("--art-library");
        bool map = userArgs.Contains("--map-editor");
        bool tca = userArgs.Contains("--tca-editor");
        bool animationEditor = userArgs.Contains("--animation-editor");
        bool observer = userArgs.Contains("--battle-observer") || userArgs.Any(a =>
            a.StartsWith("--observer-case=", StringComparison.Ordinal) || a.StartsWith("--observer-case-input=", StringComparison.Ordinal));
        bool world = userArgs.Contains("--world");
        bool exploration = userArgs.Contains("--exploration");
        bool exploration3D = userArgs.Contains("--exploration-3d");
        bool recruitment = userArgs.Contains("--recruitment");
        // 显式模式只允许一个世界所有者；原有烟测始终优先处理。
        if (new[] { editor, landmarks, regions, map, artLibrary, tca, animationEditor, observer, world, exploration, exploration3D, recruitment }.Count(enabled => enabled) > 1)
            throw new InvalidOperationException("不能同时指定编辑器、观察器、探索或世界宿主模式。");
        if (recruitment) return ClientHostMode.Recruitment;
        if (artLibrary) return ClientHostMode.ArtLibrary;
        if (editor) return ClientHostMode.TemplateEditor;
        if (landmarks) return ClientHostMode.LandmarkEditor;
        if (regions) return ClientHostMode.RegionEditor;
        if (map) return ClientHostMode.MapEditor;
        if (tca) return ClientHostMode.TcaEditor;
        if (animationEditor) return ClientHostMode.AnimationEditor;
        if (observer) return ClientHostMode.Observer;
        if (exploration) return ClientHostMode.Exploration;
        if (exploration3D) return ClientHostMode.Exploration3D;
        if (world) return ClientHostMode.World;
        string? requestedScene = engineArgs.LastOrDefault(a => a.EndsWith(".tscn", StringComparison.OrdinalIgnoreCase));
        string? scene = !string.IsNullOrWhiteSpace(requestedScene) ? requestedScene
            : !string.IsNullOrWhiteSpace(currentScene) ? currentScene : defaultScene;
        if (string.Equals(Path.GetFileName(scene), Path.GetFileName(ArtLibraryScene), StringComparison.OrdinalIgnoreCase))
            return ClientHostMode.ArtLibrary;
        if (scene?.EndsWith("character_template_editor.tscn", StringComparison.OrdinalIgnoreCase) == true)
            return ClientHostMode.TemplateEditor;
        if (string.Equals(Path.GetFileName(scene), Path.GetFileName(LandmarkEditorScene), StringComparison.OrdinalIgnoreCase))
            return ClientHostMode.LandmarkEditor;
        if (string.Equals(Path.GetFileName(scene), Path.GetFileName(RegionEditorScene), StringComparison.OrdinalIgnoreCase))
            return ClientHostMode.RegionEditor;
        if (string.Equals(Path.GetFileName(scene), Path.GetFileName(MapEditorScene), StringComparison.OrdinalIgnoreCase))
            return ClientHostMode.MapEditor;
        if (string.Equals(Path.GetFileName(scene), Path.GetFileName(TcaEditorScene), StringComparison.OrdinalIgnoreCase))
            return ClientHostMode.TcaEditor;
        if (string.Equals(Path.GetFileName(scene), Path.GetFileName(AnimationEditorScene), StringComparison.OrdinalIgnoreCase))
            return ClientHostMode.AnimationEditor;
        if (scene?.EndsWith("battle_observer.tscn", StringComparison.OrdinalIgnoreCase) == true)
            return ClientHostMode.Observer;
        if (string.Equals(Path.GetFileName(scene), "exploration_view.tscn", StringComparison.OrdinalIgnoreCase))
            return ClientHostMode.Exploration;
        if (string.Equals(Path.GetFileName(scene), Path.GetFileName(Exploration3DScene), StringComparison.OrdinalIgnoreCase))
            return ClientHostMode.Exploration3D;
        // 单独预览人物格及其组件时仅准备客户端资源，不启动世界。
        if (Path.GetFileName(scene) is "test_home.tscn" or "battle_window_check.tscn"
            or "CharacterCell.tscn" or "Character.tscn" or "BehaviorCard.tscn" or "BehaviorCardGroup.tscn"
            or "CharacterMenu.tscn" or "CharacterMenuButton.tscn" or "CharacterInfo.tscn")
            return ClientHostMode.TestHome;
        return ClientHostMode.World;
    }

    /// <summary>由 Godot 宿主提供数据目录，核心不依赖引擎的程序集加载方式。</summary>
    public override void _Ready()
    {
        _instance = this;
        GetTree().SceneChanged += FinishNavigation;
        try
        {
            ReloadAssets();
            CurrentMode = ResolveHostMode(OS.GetCmdlineUserArgs(), OS.GetCmdlineArgs(),
                GetTree().CurrentScene?.SceneFilePath, ProjectSettings.GetSetting("application/run/main_scene").AsString());
            if (CurrentMode == ClientHostMode.TestHome &&
                UI.ObserverSessionOutput.Argument("--check-npc-appearance-visual=") is { Length: > 0 } appearanceOutput)
            {
                _ = UI.NpcAppearanceVisualCheck.Run(GetTree(), appearanceOutput);
                return;
            }
            if (CurrentMode == ClientHostMode.TestHome &&
                UI.ObserverSessionOutput.Argument("--check-art-library=") is { Length: > 0 } artCheck)
            {
                _ = UI.ArtLibrary.ArtLibraryCheck.Run(GetTree(), artCheck);
                return;
            }
            if (CurrentMode == ClientHostMode.TestHome && OS.GetCmdlineUserArgs().Contains("--check-asset-pipeline"))
                _ = UI.AssetPipelineCheck.Run(GetTree());
            if (CurrentMode == ClientHostMode.TestHome && OS.GetCmdlineUserArgs().Contains("--check-landmarks"))
                _ = UI.Landmarks.LandmarkEditorCheck.Run(GetTree());
            if (CurrentMode != ClientHostMode.World && CurrentMode != ClientHostMode.CoreSmokeTest)
            {
                SetPhysicsProcess(false);
                if (CurrentMode == ClientHostMode.ObserverWorker)
                {
                    UI.ObserverWorker.Start(this);
                    return;
                }
                // 显式模式允许从默认首页直达；F6 的场景路径已由上面的判定识别。
                if (CurrentMode != ClientHostMode.TestHome)
                    Callable.From(() => OpenTool(CurrentMode)).CallDeferred();
                return;
            }
            string baseDir = ResolveDataRoot();
            LogMgr.LogFilePath = ProjectSettings.GlobalizePath("user://Logs/game.log");
            WorldMgr.Initialize(12345, baseDir, preparedAssets: Assets.Catalog, preparedAppearance: Assets.Appearance(baseDir));
            _ownsWorld = true;
            WorldMgr.Start();
            _running = true;
            GD.Print($"[GameBootstrap] Core loaded: {typeof(WorldMgr).Assembly.GetName().Name}; data={baseDir}");

            if (CurrentMode == ClientHostMode.CoreSmokeTest)
            {
                for (int i = 0; i < 3; i++) WorldMgr.Tick(1f / 60f);
                if (NpcDefineMgr.Instance.Get("test_npc_a") == null || PlaneMgr.Instance.MainPlane.Tiles.Count == 0)
                    throw new InvalidOperationException($"核心数据未成功加载：NPC={NpcDefineMgr.Instance.Get("test_npc_a") != null}, tiles={PlaneMgr.Instance.MainPlane.Tiles.Count}");
                GD.Print($"CORE_SMOKE_OK seed={WorldTime.RandomSeed} ticks={WorldTime.CurrentTick} tiles={PlaneMgr.Instance.MainPlane.Tiles.Count}");
                SetPhysicsProcess(false);
                GetTree().Quit();
            }
        }
        catch (Exception exception)
        {
            _running = false;
            GD.PushError($"[GameBootstrap] {exception}");
            GetTree().Quit(1);
        }
    }

    public static void OpenHome() => OpenTool(ClientHostMode.TestHome);

    /// <summary>切换前先交给目标宿主模式，旧页面的退出回调仍然只释放自己的资源。</summary>
    public static void OpenTool(ClientHostMode target) => _instance?.Navigate(target);

    internal static void LoadGame(string slot)
    {
        if (CurrentMode == ClientHostMode.TestHome) _instance!.Navigate(ClientHostMode.NewGame, slot);
    }

    // 场景借用正式会话。只有开局才出生，读档和重新查看培养都沿用已建立的世界。
    internal static ExplorationSession EnterGame()
    {
        var host = _instance!;
        CurrentGame ??= host.loadedGame ?? ExplorationSession.OpenNewGame();
        host.loadedGame = null;
        return CurrentGame;
    }

    internal static void EndGame()
    {
        CurrentGame?.Dispose();
        CurrentGame = null;
    }

    private void Navigate(ClientHostMode target, string? slot = null)
    {
        string scene = target switch
        {
            ClientHostMode.TestHome => HomeScene,
            ClientHostMode.NewGame or ClientHostMode.Exploration or ClientHostMode.Recruitment => ExplorationScene,
            ClientHostMode.Exploration3D => Exploration3DScene,
            ClientHostMode.TemplateEditor => TemplateScene,
            ClientHostMode.MapEditor or ClientHostMode.LandmarkEditor or ClientHostMode.RegionEditor => MapEditorScene,
            ClientHostMode.ArtLibrary => ArtLibraryScene,
            ClientHostMode.TcaEditor => TcaEditorScene,
            ClientHostMode.AnimationEditor => AnimationEditorScene,
            ClientHostMode.Observer => BattleWindows.BattleLauncher.ObserverScene,
            _ => throw new ArgumentOutOfRangeException(nameof(target))
        };
        var tree = GetTree();
        if (_changingScene || tree.CurrentScene?.SceneFilePath == scene) return;
        var previous = CurrentMode;
        _changingScene = true;
        var error = Error.Failed;
        try
        {
            // 探索页按原绑定恢复个人培养或天下，无须为组织档临时挑选成员。
            if (slot != null) loadedGame = ExplorationSession.Load(slot);
            CurrentMode = target;
            error = tree.ChangeSceneToFile(scene);
            if (error == Error.Ok)
            {
                if (target == ClientHostMode.TestHome) EndGame();
                return;
            }
            if (slot != null) throw new InvalidOperationException($"无法进入探索场景：{error}");
            GD.PushError($"无法切换到场景 {scene}：{error}");
        }
        finally
        {
            if (error != Error.Ok)
            {
                CurrentMode = previous;
                FinishNavigation();
            }
        }
    }

    private void FinishNavigation()
    {
        // 场景未能接手时，由宿主收回临时持有的世界。
        loadedGame?.Dispose();
        loadedGame = null;
        _changingScene = false;
    }

    /// <summary>使用物理帧步长推进引擎无关的世界逻辑。</summary>
    public override void _PhysicsProcess(double delta)
    {
        if (_running) WorldMgr.Tick((float)delta);
    }

    /// <summary>释放当前宿主持有的核心状态和客户端实例缓存。</summary>
    public override void _ExitTree()
    {
        GetTree().SceneChanged -= FinishNavigation;
        loadedGame?.Dispose();
        loadedGame = null;
        EndGame();
        _instance = null;
        _running = false;
        _assetInstances.Dispose();
        assets.End();
        if (_ownsWorld) WorldMgr.End();
        _ownsWorld = false;
    }
}
