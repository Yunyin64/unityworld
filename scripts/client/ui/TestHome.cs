using Godot;
using System;
using System.Collections.Generic;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Save;
using UnityWorld.Game.World;
using Xianxia.Client.Battle;
using Xianxia.Client.BattleWindows;

namespace Xianxia.Client.UI;

/// <summary>首页提供工具入口，配装测试按需建立世界。</summary>
public partial class TestHome : Control
{
    private const string LoadoutScene = "res://scenes/loadout/player_card_loadout.tscn";
    private ClientUiScale? _settings;
    private HSlider _slider = null!;
    private Label _percent = null!;
    private OptionButton saveSlots = null!;
    private Button loadGame = null!;
    private Label loadError = null!;
    private Npc? loadoutActor;
    private PlayerCardLoadout? loadout;
    private bool ownsLoadoutWorld;

    /// <summary>绑定首页工具和缩放设置。</summary>
    public override void _Ready()
    {
        if (GameBootstrap.CurrentMode != ClientHostMode.TestHome) return;
        Resized += FitMenu;
        FitMenu();
        _settings = GetNode<ClientUiScale>("/root/ClientUiScale");
        _slider = GetNode<HSlider>("%ScaleSlider");
        _percent = GetNode<Label>("%ScalePercent");
        _slider.ValueChanged += value => _settings.SetPercent((int)value);
        _settings.Changed += RefreshScale;
        RefreshScale(_settings.Percent);
        GetNode<Button>("%NewGame").Pressed += () => OpenTool(ClientHostMode.NewGame);
        saveSlots = GetNode<OptionButton>("%SaveSlots");
        loadGame = GetNode<Button>("%LoadGame");
        loadError = GetNode<Label>("%LoadError");
        saveSlots.ItemSelected += index =>
        {
            saveSlots.TooltipText = saveSlots.GetItemText((int)index);
            loadError.Hide();
        };
        loadGame.Pressed += LoadSelectedGame;
        ListSaves();
        GetNode<Button>("%Recruitment").Pressed += () => OpenTool(ClientHostMode.Recruitment);
        GetNode<Button>("%MapTest").Pressed += () => OpenTool(ClientHostMode.Exploration);
        GetNode<Button>("%Map3D").Pressed += () => OpenTool(ClientHostMode.Exploration3D);
        GetNode<Button>("%TemplateEditor").Pressed += () => OpenTool(ClientHostMode.TemplateEditor);
        // 同窗战斗由独立模拟进程驱动，返回时保留首页和已打开的配装会话。
        GetNode<Button>("%BattleTest").Pressed += () =>
            BattleLauncher.OpenBattle(BattleCaseCatalog.Load(BattleLauncher.CatalogPath), BattleWindowMode.CurrentWindow);
        GetNode<Button>("%TcaEditor").Pressed += () => OpenTool(ClientHostMode.TcaEditor);
        GetNode<Button>("%AnimationEditor").Pressed += () => OpenTool(ClientHostMode.AnimationEditor);
        GetNode<Button>("%ArtLibrary").Pressed += () => OpenTool(ClientHostMode.ArtLibrary);
        GetNode<Button>("%MapEditor").Pressed += () => OpenTool(ClientHostMode.MapEditor);
        GetNode<Button>("%CardLoadout").Pressed += OpenLoadout;
        GetNode<Button>("%LeaveLoadoutSession").Pressed += () =>
        {
            EndLoadoutSession();
            GetNode<Control>("%LeaveLoadoutSession").Hide();
            GetNode<Button>("%CardLoadout").GrabFocus();
        };
        if (Array.Exists(OS.GetCmdlineUserArgs(), argument => argument == "--check-tutorial-combat"))
            _ = PlayerLoadoutHostCheck.CheckTutorialCombat(this);
        else if (Array.Exists(OS.GetCmdlineUserArgs(), argument => argument == "--check-hex-backpack"))
            _ = PlayerLoadoutHostCheck.CheckHexBackpack(this);
        else if (Array.Exists(OS.GetCmdlineUserArgs(), argument => argument == "--check-player-loadout-host"))
            _ = PlayerLoadoutHostCheck.Run(this);
        else if (Array.Exists(OS.GetCmdlineUserArgs(), argument => argument == "--check-card-tip-loadout"))
            _ = PlayerLoadoutHostCheck.Run(this, cardTipOnly: true);
        else if (Array.Exists(OS.GetCmdlineUserArgs(), argument => argument == "--check-cultivation-reward-picker"))
            _ = PlayerLoadoutHostCheck.Run(this, rewardPickerOnly: true);
    }

    // 首页只列文件名，玩家点读取后再装配世界。
    private void ListSaves()
    {
        try
        {
            var slots = SaveMgr.ListSlots(GameBootstrap.SaveDirectory);
            if (slots.Length == 0) return;
            foreach (string slot in slots) saveSlots.AddItem(slot);
            saveSlots.Select(0);
            saveSlots.TooltipText = slots[0];
            saveSlots.Disabled = loadGame.Disabled = false;
        }
        catch (Exception error)
        {
            loadError.Text = $"无法查看存档：{error.Message}";
            loadError.Show();
            GD.PushError(error.ToString());
        }
    }

    private void LoadSelectedGame()
    {
        if (!IsInsideTree() || loadout != null || loadGame.Disabled || saveSlots.Selected < 0) return;
        string slot = saveSlots.GetItemText(saveSlots.Selected);
        loadGame.Disabled = true;
        loadError.Hide();
        try
        {
            EndLoadoutSession();
            GetNode<Control>("%LeaveLoadoutSession").Hide();
            GameBootstrap.LoadGame(slot);
        }
        catch (Exception error)
        {
            loadGame.Disabled = false;
            loadError.Text = $"读取「{slot}」失败：{error.Message}";
            loadError.Show();
            GD.PushError(error.ToString());
        }
    }

    // 放大 UI 后，所有入口仍在窗口内，长菜单可滚动。
    private void FitMenu()
    {
        var menu = GetNode<Control>("Menu");
        float halfHeight = Mathf.Min(342f, Mathf.Max(0f, Size.Y * 0.5f - 12f));
        menu.OffsetTop = -halfHeight;
        menu.OffsetBottom = halfHeight;
    }

    private void RefreshScale(int percent)
    {
        _slider.SetValueNoSignal(percent);
        _percent.Text = $"{percent}%";
    }

    private void OpenTool(ClientHostMode mode)
    {
        EndLoadoutSession();
        GetNode<Control>("%LeaveLoadoutSession").Hide();
        GameBootstrap.OpenTool(mode);
    }

    private void OpenLoadout()
    {
        if (loadout != null) return;
        var errorLabel = GetNode<Label>("%LoadoutError");
        errorLabel.Hide();
        try
        {
            loadoutActor ??= CreateLoadoutActor();
            var scene = GD.Load<PackedScene>(LoadoutScene)
                ?? throw new InvalidOperationException("找不到功法背包场景。");
            loadout = scene.Instantiate<PlayerCardLoadout>();
            loadout.Closed += CloseLoadoutWindow;
            AddChild(loadout);
            loadout.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            GetNode<Control>("Menu").Hide();
            loadout.Open(loadoutActor);
        }
        catch (Exception error)
        {
            CloseLoadoutWindow();
            EndLoadoutSession();
            GetNode<Control>("%LeaveLoadoutSession").Hide();
            errorLabel.Text = $"功法背包开启失败：{error.Message}";
            errorLabel.Show();
            GD.PushError(error.ToString());
        }
    }

    private Npc CreateLoadoutActor()
    {
        string root = GameBootstrap.ResolveDataRoot();
        WorldMgr.Initialize(12345, root, preparedAssets: GameBootstrap.Assets.Catalog,
            preparedAppearance: GameBootstrap.Assets.Appearance(root));
        ownsLoadoutWorld = true;
        WorldMgr.Start();

        var template = NpcDefineMgr.Instance.Get("test_npc_b")
            ?? throw new InvalidOperationException("找不到配装测试角色模板 test_npc_b。");
        var birth = NpcDefineMgr.ToBirthContext(template);
        birth.AssemblySource = NpcAssemblySource.Player;
        // 测试角色从空丹田开始。按真实获得流程附加已配置的演示卡。
        birth.Set("InitRealmId", "ling_qi_refining");
        birth.Set("InitialCardIds", new[] { "card_jin_slash", "card_jin_heavy_slash", "card_monster_langya" });
        birth.Set("InitGongFa", new List<InitGongFaEntry>
        {
            new() { DefineId = "Ling_XuanRui", CurrentPoint = 120 },
            new() { DefineId = "Ling_XuanSheng", CurrentPoint = 16 }
        });
        birth.Set("InitEquip", new List<InitEquipEntry>());
        var actor = NpcMgr.Instance.Birth(birth);
        actor.GainEquip("card_fabao_jian", "long_sword");
        return actor;
    }

    private void CloseLoadoutWindow()
    {
        if (loadout != null)
        {
            loadout.Closed -= CloseLoadoutWindow;
            loadout.Hide();
            loadout.QueueFree();
            loadout = null;
        }
        GetNode<Control>("Menu").Show();
        GetNode<Control>("%LeaveLoadoutSession").Visible = ownsLoadoutWorld;
        GetNode<Button>("%CardLoadout").GrabFocus();
    }

    private void EndLoadoutSession()
    {
        loadoutActor = null;
        if (!ownsLoadoutWorld) return;
        ownsLoadoutWorld = false;
        WorldMgr.End();
    }

    /// <summary>退出首页时释放本页建立的测试世界。</summary>
    public override void _ExitTree()
    {
        Resized -= FitMenu;
        if (_settings != null) _settings.Changed -= RefreshScale;
        _settings = null;
        if (loadout != null) loadout.Closed -= CloseLoadoutWindow;
        EndLoadoutSession();
    }
}
