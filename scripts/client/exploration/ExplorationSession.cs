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

/// <summary>正式游戏持有玩家组织，按需绑定正在查看的成员培养。地图测试仅跟随观察角色。</summary>
public sealed class ExplorationSession : IDisposable
{
    private readonly int _seed;
    private int _npcId;
    private Npc? activeNpc;
    private Train? train;
    private ExplorationSnapshot? snapshot;
    private bool _ownsWorld;

    // 离开个人培养时，组织与世界仍属于本局。
    internal Sect? PlayerSect { get; private set; }
    internal int? ActiveNpcId => activeNpc?.Id;
    internal Train? Training => train;
    internal string? SaveSlot { get; private set; }

    // 培养日期只属于当前轮次。普通地图与收徒观察仍读世界周历。
    private WorldDate DisplayDate => train != null && train.NpcId == _npcId ? train.CurrentDate : WorldTime.CurrentDate;

    private ExplorationSession(int seed) => _seed = seed;

    /// <summary>当前个人培养或测试地图的快照。只有组织时不生成个人快照。</summary>
    public ExplorationSnapshot Snapshot => snapshot ?? throw new InvalidOperationException("当前没有正在查看的修士。");

    /// <summary>地图、收徒和三维探索沿用普通角色出生。</summary>
    public static ExplorationSession Open(int seed = 12345) => Open(seed, newGame: false);

    /// <summary>新局先创建玩家组织，再接收首位修士并开始他的开局培养。</summary>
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
            if (newGame)
            {
                var (sect, actor) = WorldPopulation.CreateOpening();
                session.PlayerSect = sect;
                if (!session.TryEnterTraining(actor.Id, "opening"))
                    throw new InvalidOperationException($"首位修士 {actor.Id} 无法开始开局培养。");
            }
            else
            {
                session._npcId = plane.Spawn(new BirthContext()).Id;
                session.snapshot = session.ReadSnapshot(session._npcId, WorldTime.CurrentDate);
            }
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    // 只有显式进入培养才允许开启轮次。先准备新快照，失败时保留原来的界面绑定。
    internal bool TryEnterTraining(int npcId, string defineId = "default")
    {
        ObjectDisposedException.ThrowIf(!_ownsWorld, this);
        if (PlayerSect == null || NpcMgr.Instance.PositionSystem.GetPosition(npcId) == null ||
            PlayerSect.StartTraining(npcId, defineId) is not { } current) return false;

        snapshot = ReadSnapshot(npcId, current.CurrentDate);
        _npcId = npcId;
        activeNpc = NpcMgr.Instance.GetById(npcId);
        train = current;
        return true;
    }

    // 解绑只结束查看。原有轮次、个人日期与故事仍归培养中的修士。
    internal void LeaveTraining()
    {
        snapshot = null;
        train = null;
        activeNpc = null;
        _npcId = 0;
    }

    // 只有明确结束当前轮次才通知培养管理器。切换成员和关闭页面只解除绑定。
    internal Train? FinishTraining()
    {
        if (train == null) return null;
        var finished = TrainMgr.Instance.Finish(train.Id);
        LeaveTraining();
        return finished;
    }

    // 核心已恢复全部培养。没有指定当前轮次时不选人、不生成个人快照。
    internal static ExplorationSession Load(string slot)
    {
        string dataRoot = GameBootstrap.ResolveDataRoot();
        var world = WorldMgr.Load(GameBootstrap.SaveDirectory, slot, dataRoot,
            GameBootstrap.Assets.Catalog, GameBootstrap.Assets.Appearance(dataRoot));
        var session = new ExplorationSession(world.RandomSeed)
        {
            _ownsWorld = true,
            SaveSlot = slot
        };
        try
        {
            session.PlayerSect = SectMgr.Instance.GetById(world.PlayerSectId)
                ?? throw new InvalidDataException($"找不到存档中的组织 {world.PlayerSectId}。");
            if (WorldTime.CurrentDate.ElapsedWeeks != world.ElapsedWeeks)
                throw new InvalidDataException("存档中的世界日期不符。");
            if (world.ActiveNpcId is int memberId)
            {
                session.activeNpc = NpcMgr.Instance.GetById(memberId)
                    ?? throw new InvalidDataException($"找不到存档中的修士 {memberId}。");
                session._npcId = memberId;
            }
            if (world.TrainId is not int trainId) return session;

            session.train = TrainMgr.Instance.GetById(trainId)
                ?? throw new InvalidDataException($"找不到修士 {world.ActiveNpcId} 的培养 {trainId}。");
            session.snapshot = session.ReadSnapshot(session._npcId, session.train.CurrentDate);
            if (session.CurrentPlayer() == null || session.Snapshot.Date != session.train.CurrentDate ||
                !session.Snapshot.CommandsEnabled || !session.Snapshot.Tiles.ContainsKey(session.Snapshot.Position))
                throw new InvalidDataException($"修士 {world.ActiveNpcId} 的状态、培养日期或所在格无法恢复。");
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    // 仅组织会话允许省去个人快照。查看培养时仍须核对玩家实际看到的行程与日期。
    internal bool CanSave(ExplorationSnapshot? expected)
    {
        if (PlayerSect == null || !ReferenceEquals(expected, snapshot) || WorldMgr.IsSavingOrLoading) return false;
        if (expected == null)
        {
            // 解除绑定不会处理成员的遭遇，也不能把未结束的迎战存进世界档。
            if (train != null || TrainMgr.Instance.GetAll().Any(t => t.Opponent != null)) return false;
            foreach (int id in PlayerSect.GetMemberIds())
            {
                if (activeNpc != null && activeNpc.Id != id) continue;
                var member = NpcMgr.Instance.GetById(id);
                if (member.CurrentStory != null || member.PendingStories.Count != 0) return false;
            }
            return true;
        }
        return expected.CommandsEnabled && train is { Opponent: null } && train.CurrentDate == expected.Date &&
            CurrentPlayer() is { CurrentStory: null, PendingStories.Count: 0 } && MatchesJourney(expected);
    }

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

    internal void Save(ExplorationSnapshot? expected, string slot, bool overwrite)
    {
        if (!CanSave(expected)) throw new InvalidOperationException("修士状态或行程已变化，请回到探索界面后重试。");
        WorldMgr.Save(GameBootstrap.SaveDirectory, slot, PlayerSect!.Id, ActiveNpcId, train?.Id, overwrite);
        SaveSlot = slot;
    }

    // 重开时可能复用同一编号。只有本局绑定、当前仍登记在所显示位置的本人可以打开窗口。
    internal Npc? CurrentPlayer()
    {
        if (!_ownsWorld || PlayerSect == null || activeNpc == null || train == null ||
            !ReferenceEquals(SectMgr.Instance?.GetById(PlayerSect.Id), PlayerSect) || !PlayerSect.HasMember(_npcId) ||
            !Snapshot.CanDrawActor || Snapshot.NpcId != _npcId ||
            !ReferenceEquals(train, TrainMgr.Instance?.GetByNpcId(_npcId))) return null;
        var manager = NpcMgr.Instance;
        var actor = manager?.GetById(Snapshot.NpcId);
        if (actor == null || !ReferenceEquals(actor, activeNpc)) return null;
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
            return snapshot = ReadSnapshot(_npcId, DisplayDate);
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
        if (PlayerSect != null && (CurrentPlayer() is not { } actor || actor.CurrentStory != null))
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
                if (PlayerSect == null) WorldMgr.AdvanceWeek();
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

    private ExplorationSnapshot ReadSnapshot(int npcId, WorldDate date, string message = "")
    {
        var mgr = NpcMgr.Instance;
        var npc = mgr.GetById(npcId) ?? throw new InvalidOperationException("角色已离开世界。");
        var position = mgr.PositionSystem.GetData(npcId);
        if (!position.IsPlaced) throw new InvalidOperationException("角色尚未落地。");
        var primary = npc.GetPrimaryBehavior();
        var plane = PlaneMgr.Instance.GetPlaneById(position.PlaneId) ?? throw new InvalidOperationException("角色所在位面已不存在。");
        var bio = mgr.BioSystem.GetData(npcId);
        var catalog = GameDataMgr.Instance.MapCatalog;
        var tiles = mgr.PositionSystem.GetVisibleTiles(npcId).ToFrozenDictionary(tile => tile.Id, tile => DescribeTile(plane, catalog, tile));
        var candidates = mgr.PositionSystem.GetMoveCandidates(npcId)
            .Where(id => id != position.TileId && tiles.ContainsKey(id)).ToFrozenSet();
        var name = npc.GetName();
        var identity = bio.NameData.DaoTitle;
        if (string.IsNullOrWhiteSpace(identity)) identity = bio.NpcType switch
        {
            NpcTypes.NpcType.Human => "人族", NpcTypes.NpcType.Monster => "妖族", NpcTypes.NpcType.Animal => "兽类", _ => ""
        };
        return new(_seed, npcId, string.IsNullOrWhiteSpace(name) ? $"修士 #{npcId}" : name, identity,
            plane.Id.Value, position.TileId, date, primary?.BehaviorId, WeeklyOrigin(primary), position.TargetTile, position.Progress,
            mgr.PositionSystem.GetActionSpeed(npc), mgr.PositionSystem.GetDisplayRadius(npc), tiles, candidates,
            npc.IsAlive && plane.State == PlaneTypes.PlaneState.Active, true, message);
    }

    internal static ExplorationTile DescribeTile(Plane plane, MapCatalog catalog, Tile tile)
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
            return snapshot = ReadSnapshot(_npcId, DisplayDate, message) with { MadeTravelProgress = madeTravelProgress };
        }
        catch (Exception ex)
        {
            // 大图读取失败仍保留最后一份可用地图。位置和日期单独复核，避免把旧角色画在错误的位面／格子上。
            var mgr = NpcMgr.Instance;
            var position = mgr?.PositionSystem.GetPosition(_npcId);
            var primary = mgr?.BehaviorSystem.GetPrimary(_npcId);
            bool located = position != null && position.PlaneId == Snapshot.PlaneId &&
                Snapshot.Tiles.ContainsKey(position.TileId) && mgr?.GetById(_npcId) != null;
            return snapshot = Snapshot with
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
        LeaveTraining();
        PlayerSect = null;
        WorldMgr.End();
    }
}
