using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Plane = UnityWorld.Game.Domain.Plane;

namespace Xianxia.Client.Exploration;

/// <summary>拥有真实世界和受控角色，每次确认行走只请求核心结算一周。</summary>
public sealed class ExplorationSession : IDisposable
{
    private readonly int _seed;
    private int _npcId;
    private Npc? player;
    private Train? train;
    private bool _ownsWorld;

    // 准备页和回放只向创建当前会话时绑定的培养实例提交。
    internal Train? Training => train;
    internal string? SaveSlot { get; private set; }

    // 培养日期只属于开局时绑定的那一轮。普通地图与收徒观察仍读世界周历。
    private WorldDate DisplayDate => train != null && train.NpcId == _npcId ? train.CurrentDate : WorldTime.CurrentDate;

    private ExplorationSession(int seed) => _seed = seed;

    public ExplorationSnapshot Snapshot { get; private set; } = null!;

    /// <summary>地图、收徒和三维探索沿用普通角色出生。</summary>
    public static ExplorationSession Open(int seed = 12345) => Open(seed, newGame: false);

    /// <summary>新局仅在主位面创建模板指定的玩家，落地后才生成首帧。</summary>
    public static ExplorationSession OpenNewGame(int seed = 12345) => Open(seed, newGame: true);

    private static ExplorationSession Open(int seed, bool newGame)
    {
        var session = new ExplorationSession(seed);
        try
        {
            // Initialize 负责清理由它自身初始化失败的部分；只有成功返回后才由本会话负责 End。
            string dataRoot = GameBootstrap.ResolveDataRoot();
            WorldMgr.Initialize(seed, dataRoot, preparedAssets: GameBootstrap.Assets.Catalog,
                preparedAppearance: GameBootstrap.Assets.Appearance(dataRoot));
            session._ownsWorld = true;
            WorldMgr.Start();
            var plane = PlaneMgr.Instance.MainPlane;
            var actor = newGame ? plane.SpawnPlayer() : plane.Spawn(new BirthContext());
            session._npcId = actor.Id;
            if (newGame)
            {
                session.player = actor;
                session.train = TrainMgr.Instance.Create(actor, defineId: "opening");
            }
            session.Snapshot = session.ReadSnapshot("");
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    // Load 已经启动了世界。只接回原修士和原培养，不再出生、开池或推进日期。
    internal static ExplorationSession Load(string slot)
    {
        string dataRoot = GameBootstrap.ResolveDataRoot();
        var world = WorldMgr.Load(GameBootstrap.SaveDirectory, slot, dataRoot,
            GameBootstrap.Assets.Catalog, GameBootstrap.Assets.Appearance(dataRoot));
        var session = new ExplorationSession(world.RandomSeed)
        {
            _ownsWorld = true,
            _npcId = world.PlayerId,
            SaveSlot = slot
        };
        try
        {
            session.player = NpcMgr.Instance.GetById(world.PlayerId)
                ?? throw new InvalidDataException($"找不到存档中的修士 {world.PlayerId}。");
            session.train = TrainMgr.Instance.GetById(world.TrainId)
                ?? throw new InvalidDataException($"找不到修士 {world.PlayerId} 的培养 {world.TrainId}。");
            if (session.train.NpcId != world.PlayerId || WorldTime.CurrentDate.ElapsedWeeks != world.ElapsedWeeks)
                throw new InvalidDataException($"修士 {world.PlayerId} 的培养归属或世界日期不符。");

            session.Snapshot = session.ReadSnapshot("");
            if (session.CurrentPlayer() == null || session.Snapshot.Date != session.train.CurrentDate ||
                !session.Snapshot.CommandsEnabled || !session.Snapshot.Tiles.ContainsKey(session.Snapshot.Position))
                throw new InvalidDataException($"修士 {world.PlayerId} 的状态、培养日期或所在格无法恢复。");
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    internal bool CanSave(ExplorationSnapshot expected) =>
        ReferenceEquals(expected, Snapshot) && expected.CommandsEnabled && !WorldMgr.IsSavingOrLoading &&
        train is { Opponent: null } && train.CurrentDate == expected.Date &&
        CurrentPlayer() is { CurrentStory: null, PendingStories.Count: 0 } && MatchesJourney(expected);

    // 限时行为即使同名也没有周行程。画面只保留当时的值，提交时再与真实数据比较。
    private static TileId? WeeklyOrigin(BehaviorData? primary) =>
        primary is { IsWeeklyManaged: true, Duration: null } ? primary.FromTile : null;

    private bool MatchesJourney(ExplorationSnapshot expected)
    {
        var mgr = NpcMgr.Instance;
        if (expected.NpcId != _npcId || mgr.GetById(_npcId) is not { } npc) return false;
        var position = mgr.PositionSystem.GetData(_npcId);
        var primary = npc.GetPrimaryBehavior();
        return position.IsPlaced && position.PlaneId == expected.PlaneId && position.TileId == expected.Position &&
            position.TargetTile == expected.TargetTile && position.Progress == expected.Progress &&
            primary?.BehaviorId == expected.PrimaryBehaviorId && WeeklyOrigin(primary) == expected.FromTile;
    }

    internal void Save(ExplorationSnapshot expected, string slot, bool overwrite)
    {
        if (!CanSave(expected)) throw new InvalidOperationException("修士状态或行程已变化，请回到探索界面后重试。");
        WorldMgr.Save(GameBootstrap.SaveDirectory, slot, _npcId, train!.Id, overwrite);
        SaveSlot = slot;
    }

    // 重开时可能复用同一编号。只有本局绑定、当前仍登记在所显示位置的本人可以打开窗口。
    internal Npc? CurrentPlayer()
    {
        if (!_ownsWorld || player == null || train == null || !Snapshot.CanDrawActor || Snapshot.NpcId != _npcId ||
            !ReferenceEquals(train, TrainMgr.Instance?.GetByNpcId(_npcId))) return null;
        var manager = NpcMgr.Instance;
        var actor = manager?.GetById(Snapshot.NpcId);
        if (actor == null || !ReferenceEquals(actor, player)) return null;
        var position = manager!.PositionSystem.GetPosition(actor.Id);
        return position != null && position.PlaneId == Snapshot.PlaneId && position.TileId == Snapshot.Position &&
            PlaneMgr.Instance?.GetPlaneById(position.PlaneId)?.ContainsNpc(actor.Id) == true &&
            actor.IsAlive ? actor : null;
    }

    /// <summary>收功已在后端记时。重放通知只刷新当前修士的快照。</summary>
    internal void PracticeSettled(PracticeResult result)
    {
        if (CurrentPlayer()?.Id != result.Stage.NpcId) return;
        Refresh($"闭关 {result.DurationWeeks} 周，功法进度 +{result.MethodGain}，修为 +{result.RealmGain}。");
    }

    internal (int? WoundId, string Issue) Heal(ExplorationSnapshot expected, BehaviorCard card, int size)
    {
        if (!ReferenceEquals(expected, Snapshot) || !expected.CommandsEnabled || train == null || CurrentPlayer() is not { } actor ||
            !ReferenceEquals(BehaviorMgr.Instance.GetCard(actor.Id, card.Id), card))
            return (null, "当前修士或闭关疗伤卡已变化，请重新选择。");
        var result = train.Heal(card.Id, expected.Date, size);
        Refresh(result.WoundId.HasValue ? $"闭关疗伤经过 {DisplayDate.ElapsedWeeks - expected.Date.ElapsedWeeks} 周。" : result.Issue);
        return result;
    }

    /// <summary>仅提交本局本人看到的探索卡与日期。耗时与日常练功由培养玩法一次结算。</summary>
    internal string Explore(ExplorationSnapshot expected, BehaviorCard card)
    {
        if (!ReferenceEquals(expected, Snapshot) || !expected.CommandsEnabled || train == null || CurrentPlayer() is not { } actor ||
            !ReferenceEquals(BehaviorMgr.Instance.GetCard(actor.Id, card.Id), card))
            return "当前修士或探索卡已变化，请重新选择。";
        var (story, issue) = train.Explore(card.Id, expected.Date);
        Refresh(story == null ? issue : $"探索经过 {DisplayDate.ElapsedWeeks - expected.Date.ElapsedWeeks} 周。");
        return issue;
    }

    /// <summary>提交后端发布的原答复，刷新选项动作实际写入的人物状态。</summary>
    internal (bool Accepted, Npc? Opponent, string Issue) Choose(StoryPrompt prompt, string optionId)
    {
        if (CurrentPlayer() is not { } actor) return (false, null, "当前修士已离开。");
        var result = StoryMgr.Instance!.TryChooseOption(actor, prompt, optionId);
        Refresh(result.Issue);
        return result;
    }

    /// <summary>换代后刷新地图，或切到同一世界中已入门的弟子。刷新失败保留原观察对象。</summary>
    internal ExplorationSnapshot Observe(Npc? actor)
    {
        ObjectDisposedException.ThrowIf(!_ownsWorld, this);
        if (actor != null && !TalentMgr.Instance.Recruits.Contains(actor))
            throw new InvalidOperationException("这名弟子已经离开本方世界。");
        int previous = _npcId;
        try
        {
            if (actor != null) _npcId = actor.Id;
            if (_npcId == previous && Snapshot.Date == DisplayDate) return Snapshot;
            return Snapshot = ReadSnapshot("");
        }
        catch
        {
            _npcId = previous;
            throw;
        }
    }

    /// <summary>绑定显示时的快照与目标。确认后先启动邻格移动，再提交第一周。</summary>
    public ExplorationSnapshot StartMove(ExplorationSnapshot expected, TileId target) => Execute(expected, target);

    /// <summary>继续该快照上已经锁定的行程，和玩家当前正在查看哪一格无关。</summary>
    public ExplorationSnapshot ContinueMove(ExplorationSnapshot expected) => Execute(expected, null);

    private ExplorationSnapshot Execute(ExplorationSnapshot expected, TileId? destination)
    {
        ObjectDisposedException.ThrowIf(!_ownsWorld, this);
        // 结算后拒绝基于旧快照的命令，确保一次地图点击只处理一周。
        if (!ReferenceEquals(expected, Snapshot)) return Snapshot;
        // 在启动行程前核对原培养实例，结束或换人后的旧指令不能推进大世界。
        if (player != null && (CurrentPlayer() is not { } actor || actor.CurrentStory != null))
            return Refresh("角色或行程已经变化，请重新确认。");
        try
        {
            var mgr = NpcMgr.Instance;
            if (!expected.CommandsEnabled || expected.Date != DisplayDate || !MatchesJourney(expected) ||
                PlaneMgr.Instance.GetPlaneById(expected.PlaneId)?.ContainsNpc(_npcId) != true)
                return Refresh("角色或行程已经变化，请重新确认。");

            if (destination is TileId target)
            {
                // 视野与候选各自来自核心。再次核对，以防角色属性、地图或占用状态在查看后发生变化。
                if (!expected.IsIdle || !expected.Candidates.Contains(target) ||
                    !mgr.PositionSystem.GetVisibleTiles(_npcId).Any(tile => tile.Id == target) ||
                    (train == null && !mgr.BehaviorSystem.TryStartMove(_npcId, target)))
                    return Refresh("当前无法前往该地。");
            }
            else if (!expected.CanContinueJourney || !mgr.HealthSystem.GetData(_npcId).IsAlive)
            {
                return Refresh("当前没有可继续的行程。");
            }

            // 只观察本次指令。世界周还会推进其他角色，不能让他们的移动触发本人的自动续行。
            string message = "当前行程未能推进。";
            double? distance = null;
            void OnMove(int id, TileId goal, double progress, float speed)
            {
                if (id == _npcId && goal == (destination ?? expected.TargetTile)) distance = progress;
            }
            void OnBlocked(int id, string? behavior, string reason)
            {
                if (id == _npcId) message = reason;
            }

            var actions = mgr.BehaviorSystem;
            actions.MoveProcessed += OnMove;
            actions.ActionBlocked += OnBlocked;
            try
            {
                if (player == null) WorldMgr.AdvanceWeek();
                else train!.Move(expected.Date, destination);
            }
            finally
            {
                actions.MoveProcessed -= OnMove;
                actions.ActionBlocked -= OnBlocked;
            }
            bool arrived = distance >= NpcSystemPosition.AdjacentDistance;
            if (distance.HasValue) message = arrived ? "已抵达目的地。" : "";
            var current = Refresh(message, !arrived && distance > expected.Progress);
            GD.Print($"[Exploration] settled week={DisplayDate.ElapsedWeeks} npc={_npcId} tile={current.Position} progress={distance} {message}");
            return current;
        }
        catch (Exception ex)
        {
            // 日期和位置可能已经变化。重读实际状态，缺少本周移动结果时停止自动续行。
            GD.PushError(ex.ToString());
            return Refresh($"行走未能完成：{ex.Message}");
        }
    }

    private ExplorationSnapshot ReadSnapshot(string message)
    {
        var mgr = NpcMgr.Instance;
        var npc = mgr.GetById(_npcId) ?? throw new InvalidOperationException("角色已离开世界。");
        var position = mgr.PositionSystem.GetData(_npcId);
        if (!position.IsPlaced) throw new InvalidOperationException("角色尚未落地。");
        var primary = npc.GetPrimaryBehavior();
        var plane = PlaneMgr.Instance.GetPlaneById(position.PlaneId) ?? throw new InvalidOperationException("角色所在位面已不存在。");
        var bio = mgr.BioSystem.GetData(_npcId);
        var catalog = GameDataMgr.Instance.MapCatalog;
        var tiles = mgr.PositionSystem.GetVisibleTiles(_npcId).ToFrozenDictionary(tile => tile.Id, tile => DescribeTile(plane, catalog, tile));
        var candidates = mgr.PositionSystem.GetMoveCandidates(_npcId)
            .Where(id => id != position.TileId && tiles.ContainsKey(id)).ToFrozenSet();
        var name = npc.GetName();
        var identity = bio.NameData.DaoTitle;
        if (string.IsNullOrWhiteSpace(identity)) identity = bio.NpcType switch
        {
            NpcTypes.NpcType.Human => "人族", NpcTypes.NpcType.Monster => "妖族", NpcTypes.NpcType.Animal => "兽类", _ => ""
        };
        return new(_seed, _npcId, string.IsNullOrWhiteSpace(name) ? $"修士 #{_npcId}" : name, identity,
            plane.Id.Value, position.TileId, DisplayDate, primary?.BehaviorId, WeeklyOrigin(primary), position.TargetTile, position.Progress,
            mgr.PositionSystem.GetActionSpeed(npc), mgr.PositionSystem.GetDisplayRadius(npc), tiles, candidates,
            npc.IsAlive && plane.State == PlaneTypes.PlaneState.Active, true, message);
    }

    private static ExplorationTile DescribeTile(Plane plane, MapCatalog catalog, Tile tile)
    {
        catalog.Tiles.TryGetValue(tile.TypeId, out var terrain);
        string regionName = "", landmarkName = "", landmarkImage = "", landmarkDrawType = "Icon";
        if (tile.RegionId is int regionId && RegionMgr.Instance.GetById(regionId) is { } region)
            regionName = catalog.Regions.TryGetValue(region.DefineId, out var regionDefinition) ? regionDefinition.DisplayName : region.DefineId;
        if (tile.LandMarkId is int landmarkId && LandMarkMgr.Instance.GetById(landmarkId) is { } landmark)
        {
            landmarkName = landmark.DefineId;
            if (catalog.LandMarks.TryGetValue(landmark.DefineId, out var definition))
            {
                landmarkName = definition.DisplayName;
                landmarkImage = definition.ImagePath;
                landmarkDrawType = definition.DrawType;
            }
        }
        List<string>? additionalNames = null;
        List<string>? additionalImages = null;
        List<string>? additionalDrawTypes = null;
        for (int index = 1; index < tile.LandMarkIds.Count; index++)
        {
            var additional = LandMarkMgr.Instance.GetById(tile.LandMarkIds[index]);
            var definition = additional == null ? null : catalog.LandMarks.GetValueOrDefault(additional.DefineId);
            if (additional != null) (additionalNames ??= new()).Add(definition?.DisplayName ?? additional.DefineId);
            (additionalImages ??= new()).Add(definition?.ImagePath ?? "");
            (additionalDrawTypes ??= new()).Add(definition?.DrawType ?? "Icon");
        }
        var label = GameBootstrap.Assets.Terrain.Legend(terrain);
        return new(tile, string.IsNullOrWhiteSpace(terrain?.DisplayName) ? tile.TypeId : terrain.DisplayName,
            label.Symbol, label.Color, regionName, landmarkName, plane.CanWalk(tile.Id))
        {
            LandmarkImage = landmarkImage, LandmarkDrawType = landmarkDrawType, TerrainAssetRef = terrain?.AssetRef ?? "",
            AdditionalLandmarkNames = additionalNames == null ? Array.Empty<string>() : additionalNames.AsReadOnly(),
            AdditionalLandmarkImages = additionalImages == null ? Array.Empty<string>() : additionalImages.AsReadOnly(),
            AdditionalLandmarkDrawTypes = additionalDrawTypes == null ? Array.Empty<string>() : additionalDrawTypes.AsReadOnly()
        };
    }

    private ExplorationSnapshot Refresh(string message, bool madeTravelProgress = false)
    {
        try
        {
            return Snapshot = ReadSnapshot(message) with { MadeTravelProgress = madeTravelProgress };
        }
        catch (Exception ex)
        {
            // 大图读取失败仍保留最后一份可用地图。位置和日期单独复核，避免把旧角色画在错误的位面／格子上。
            var mgr = NpcMgr.Instance;
            var position = mgr?.PositionSystem.GetPosition(_npcId);
            var primary = mgr?.BehaviorSystem.GetPrimary(_npcId);
            bool located = position != null && position.PlaneId == Snapshot.PlaneId &&
                Snapshot.Tiles.ContainsKey(position.TileId) && mgr?.GetById(_npcId) != null;
            return Snapshot = Snapshot with
            {
                CanDrawActor = located,
                Date = DisplayDate,
                Position = position?.TileId ?? Snapshot.Position,
                PrimaryBehaviorId = primary?.BehaviorId,
                FromTile = WeeklyOrigin(primary),
                TargetTile = position?.TargetTile,
                Progress = position?.Progress ?? 0,
                Speed = float.NaN,
                Candidates = FrozenSet<TileId>.Empty,
                MadeTravelProgress = false,
                CommandsEnabled = located && position?.TargetTile != null,
                Message = Join(message, $"角色视野读取失败：{ex.Message}")
            };
        }
    }

    private static string Join(string first, string last) => string.IsNullOrWhiteSpace(first) ? last : first + " " + last;

    public void Dispose()
    {
        if (!_ownsWorld) return;
        _ownsWorld = false;
        player = null;
        train = null;
        WorldMgr.End();
    }
}
