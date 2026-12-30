using System.Text.Json;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.Save;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

public static partial class WorldSaveTests
{
    private sealed class ExtraData : IDomainDataBase
    {
        /// <summary>普通可写属性，增添后不需要配置字段清单。</summary>
        public int Points { get; set; }
        /// <summary>只在当前局有效的回调。</summary>
        public Action Changed { get; set; }
        /// <summary>不能为了保存读取投影。</summary>
        public int Preview => throw new InvalidOperationException("存档访问了计算属性");
        void IDomainDataBase.Log() { }
        IDomainDataBase IDomainDataBase.Clone() => (ExtraData)MemberwiseClone();
    }

    private sealed class ExtraSystem : NpcSystemBase<ExtraData>
    {
        protected override Dictionary<int, ExtraData> _dataTable { get; set; } = [];
        /// <summary>本用例只检查登记和存读。</summary>
        public override void OnTick(Npc npc, float deltaTime) { }
    }

    private sealed class TableOwner
    {
        /// <summary>自动收集的第一张角色表。</summary>
        public ExtraSystem First { get; } = new();
        /// <summary>同类型、不同实例的新增系统。</summary>
        public ExtraSystem Second { get; } = new();
        /// <summary>卡牌系统也保留卡号。</summary>
        public readonly CardSystemItem Items = new();
        /// <summary>未提交的编辑副本，和持卡表使用同一种数据。</summary>
        public NpcCardData Draft { get; } = new() { AllCardIds = [991] };
        /// <summary>只在当前拼点中存在的临时数据。</summary>
        public ContestData Contest { get; } = new() { ContestValue = 992 };
    }

    private static void SystemTables()
    {
        var npc = new Npc(11);
        var other = new Npc(38);
        var card = new Card { Id = 73 };
        foreach (int points in new[] { 19, 51 })
        {
            var file = NewFile();
            var source = new TableOwner();
            source.First.Register(npc, new() { Points = points });
            source.First.Register(other, new() { Points = points + 1 });
            source.Second.Register(npc, new() { Points = 7 });
            source.Items.Register(card, new() { CardId = card.Id });
            SaveMgr.WithRecords(file, true, () => SaveMgr.WriteAllTables(source));
            Check(file.Managers[nameof(TableOwner)].Count == 3, "只收集三个系统，忽略编辑草稿和临时拼点");
            source.First.GetData(npc.Id).Points = -1;

            var target = new TableOwner();
            var records = file.Managers[nameof(TableOwner)];
            var missing = records[nameof(target.Second)];
            records.Remove(nameof(target.Second));
            var error = Reject<InvalidDataException>(() =>
                SaveMgr.WithRecords(file, false, () => SaveMgr.ReadAllTables(target)));
            Check(error.Message.Contains("TableOwner.Second"), "缺少必需系统表时定位成员");
            Reject<InvalidOperationException>(() => _ = target.First.PendingData);
            records.Add(nameof(target.Second), missing);
            SaveMgr.WithRecords(file, false, () =>
            {
                SaveMgr.ReadAllTables(target);
                Check(target.First.RegisteredCount == 0 && target.Items.RegisteredCount == 0,
                    "读表不提前登记实例");
                Check(target.First.PendingData.Count == 2 && target.First.PendingData[11].Points == points &&
                    target.First.PendingData[38].Points == points + 1 && target.Second.PendingData[11].Points == 7,
                    "按原键取回本局各表，不缓存上局实例或跟随原对象改变");
                Check(target.Items.PendingData[73].CardId == 73, "按原卡号读取卡牌表");
                target.First.Register(npc, target.First.PendingData[11]);
            });
            Check(target.First.GetData(11).Points == points, "由管理器决定接入时机");
            Reject<InvalidOperationException>(() => _ = target.First.PendingData);
        }
    }

    private static void TableScope()
    {
        const string owner = nameof(NpcMgr);
        var file = NewFile();
        var traits = new TraitMgr();
        var methods = new GongFaMgr();
        var source = new NpcMgr();
        var npc = new Npc(file.World.ActiveNpcId.Value);
        var temporary = new Npc(18);
        source.BioSystem.Register(npc, new());
        source.HealthSystem.Register(npc, new() { AgeWeeks = 800, BaseLifespanWeeks = 15000 });
        source.HealthSystem.Register(temporary, new() { AgeWeeks = 250 });
        source.TraitSystem.Register(npc, new());
        source.StorySystem.Register(npc, new());
        var action = new BehaviorData
        {
            BehaviorId = "custom_action", Duration = 12, Random = new UnityWorld.Core.Rng(15),
            StoryEntries = [new BehaviorStoryEntry { Trigger = BehaviorStoryTrigger.OnTimer, StoryTags = ["试验"], Delay = 7 }]
        };
        source.BehaviorSystem.Register(npc, new NpcBehaviorData { PrimaryBehavior = action });
        source.BehaviorSystem.Register(temporary, new NpcBehaviorData());
        var clone = source.BehaviorSystem.GetData(npc.Id).Clone();
        clone.PrimaryBehavior.StoryEntries[0].HasTriggered = true;
        clone.PrimaryBehavior.StoryEntries[0].StoryTags.Clear();
        Check(!action.StoryEntries[0].HasTriggered && action.StoryEntries[0].StoryTags.Single() == "试验",
            "复制行为槽不会改写正式行为的计时和标签");
        var position = new NpcPositionData { IsPlaced = true, TileId = TileId.Zero, TargetTile = TileId.Zero.Neighbor(0) };
        Reject<InvalidDataException>(() => SaveMgr.ValidateBehavior(npc.Id, position, clone));
        clone.PrimaryBehavior = new BehaviorData
        {
            BehaviorId = BehaviorMgr.MoveId, IsWeeklyManaged = true, FromTile = TileId.Zero
        };
        SaveMgr.ValidateBehavior(npc.Id, position, clone);
        position.TargetTile = null;
        Reject<InvalidDataException>(() => SaveMgr.ValidateBehavior(npc.Id, position, clone));
        Check(source.Add(npc.Id, npc), "登记未落地的正式角色");
        source.InventorySystem.Register(npc, new() { NpcId = npc.Id });
        source.CardSystem.Register(npc, new() { AllCardIds = [31] });
        source.CardSystem.Register(temporary, new() { AllCardIds = [99] });
        source.CultivationSystem.Register(npc, new() { PracticeData = new() { RealmProgress = 37 } });

        var cards = new CardMgr(73);
        foreach (var id in new[] { 31, 99, 42 })
        {
            var card = new Card { Id = id, DefineId = "sword", ParentCardId = id };
            cards.DataSystem.Register(card, new());
            cards.KeywordSystem.Register(card, new() { Keywords = ["Passive"], MainKeyword = "Passive" });
            cards.ItemSystem.Register(card, new() { CardId = id });
            cards.GongFaSystem.Register(card, new() { CardId = id });
            cards.EquipSystem.Register(card, new() { CardId = id });
            cards.Add(id, card);
        }
        var missing = Reject<InvalidDataException>(() =>
            SaveMgr.WithRecords(NewFile(), true, () => SaveMgr.WriteAllTables(source)));
        Check(missing.Message.Contains(owner) && missing.Message.Contains("System"), "特殊表漏交时指出成员");

        SaveMgr.WithRecords(file, true, () =>
        {
            // 故事和特质仍手动交表，行为已可直接随系统表存读。
            SaveMgr.Write(owner, nameof(source.StorySystem), new[] { 7, 2 });
            SaveMgr.Write(owner, nameof(source.TraitSystem), Array.Empty<int>());
            SaveMgr.WriteAllTables(source);
            SaveMgr.Write(nameof(CardMgr), SaveMgr.CardRecords, SaveMgr.FormalCardIds(cards).ToDictionary(id => id,
                id => new SaveModel.CardRecord { DefineId = cards.GetById(id).DefineId, ParentCardId = id }));
            SaveMgr.WriteAllTables(cards);
        });
        var records = file.Managers[owner];
        Check(!records.ContainsKey(nameof(source.InventorySystem)) && !records.ContainsKey(nameof(NpcPracticeData)) &&
            !records.ContainsKey(nameof(NpcCultivationData.PracticeData)), "可推导表和嵌套数据不另立记录");
        var target = new NpcMgr();
        var savedCards = new CardMgr(95);
        SaveMgr.WithRecords(file, false, () =>
        {
            SaveMgr.ReadAllTables(target);
            SaveMgr.ReadAllTables(savedCards);
            Check(target.HealthSystem.PendingData.Count == 1 && target.HealthSystem.PendingData[npc.Id].GetHealth() == 14200,
                "健康表只保存正式修士");
            var missingHealth = Reject<InvalidDataException>(() => SaveMgr.ReadTable<NpcHealthData>(owner,
                nameof(source.HealthSystem), new HashSet<int> { npc.Id, temporary.Id }));
            Check(missingHealth.Message.Contains(nameof(source.HealthSystem)) && missingHealth.Message.Contains(temporary.Id.ToString()),
                "缺行时指明健康表和缺少的编号");
            Check(target.CardSystem.PendingData.Count == 1 &&
                target.CardSystem.PendingData[npc.Id].AllCardIds.SequenceEqual([31]), "只读取正式角色持卡");
            Check(savedCards.DataSystem.PendingData.Keys.ToHashSet().SetEquals([31, 42]) &&
                savedCards.KeywordSystem.PendingData.Keys.ToHashSet().SetEquals([31, 42]) &&
                !savedCards.ItemSystem.PendingData.ContainsKey(99), "保留独立卡，临时卡及附属记录不进入正式表");
            Check(target.CultivationSystem.PendingData[npc.Id].PracticeData.RealmProgress == 37, "境界进度随修行表读取");
            var behaviors = target.BehaviorSystem.PendingData;
            Check(behaviors.Count == 1 && behaviors[npc.Id].PrimaryBehavior is
                { BehaviorId: "custom_action", Duration: 12, UsesRandom: true } restored &&
                restored.StoryEntries.Single().StoryTags.Single() == "试验" &&
                !records[nameof(source.BehaviorSystem)].GetRawText().Contains("\"Random\""),
                "行为表自动读取自定义标识和嵌套规则，不保存临时人物与随机源对象");
            Check(SaveMgr.Read<int[]>(owner, nameof(target.StorySystem)).SequenceEqual([7, 2]),
                "显式提交的特殊表不被自动表覆盖");
        });
        savedCards.End();
        methods.End();
        traits.End();
    }

    private static void DataRoundTrip(string directory)
    {
        const string owner = "Data";
        var file = NewFile();
        var appearance = new NpcAppearanceData { Height = 1.75f };
        appearance.Parts.Add("Hair", new("hair_a", "a", "blue"));
        var practice = new NpcPracticeData { CurrentRealmId = "realm" };
        practice.NowGongFaCardIds.AddRange([73, 31]);
        var tile = new TileId(-3, 9);
        var rewards = new GongFaRewardData();
        rewards.Candidates.Add(2, ["B", "A"]);
        rewards.GrantedCardIds.Add(2, 191);
        SaveMgr.WithRecords(file, true, () =>
        {
            SaveMgr.Write(owner, "Appearance", appearance);
            SaveMgr.Write(owner, "Position", new NpcPositionData
            {
                IsPlaced = true, BirthOrder = 4_000_000_001, PlaneId = 2, TileId = tile
            });
            SaveMgr.Write(owner, "Planes", new Dictionary<PlaneId, Dictionary<TileId, int>>
            {
                [new PlaneId(2)] = new() { [tile] = 7 }, [new PlaneId(4)] = new() { [tile] = 12 }
            });
            SaveMgr.Write(owner, "Backpack", new NpcBackpackData
            {
                Cells = { [(3, 2)] = new(3, 2) { IsEquipCell = true } },
                PlacedCards = [new() { CardId = 31, Position = new BackpackPosition(-1, 2),
                    Rotation = BackpackRotation.Clockwise60, OccupiedCells = [new(3, 2)] }],
                PendingWounds = { [73] = null }
            });
            SaveMgr.Write(owner, "Cards", new NpcCardData
            {
                AllCardIds = [73, 31], AllCards = [new Card { Id = 73 }, new Card { Id = 31 }]
            });
            SaveMgr.Write(owner, "Cost", new CardBaseData { ManaCost = { [ElementType.Dust] = 3 } });
            SaveMgr.Write(owner, "Practice", practice);
            SaveMgr.Write(owner, "Rewards", rewards);
            SaveMgr.Write(owner, "Extra", new ExtraData { Points = 28, Changed = () => { } });
        });
        SaveMgr.WriteFile(directory, "字段", file);
        var loaded = SaveMgr.ReadFile(directory, "字段");
        var records = loaded.Managers[owner];
        Check(!records["Cards"].TryGetProperty("AllCards", out _) &&
            !records["Practice"].TryGetProperty("CurrentRealm", out _) &&
            !records["Backpack"].TryGetProperty("ValidCells", out _) &&
            !records["Backpack"].GetProperty("PlacedCards")[0].TryGetProperty("OccupiedCells", out _) &&
            !records["Extra"].TryGetProperty("Changed", out _) && !records["Extra"].TryGetProperty("Preview", out _),
            "不写入实例引用、计算属性、占格缓存和事件回调");
        SaveMgr.WithRecords(loaded, false, () =>
        {
            var look = SaveMgr.Read<NpcAppearanceData>(owner, "Appearance");
            Check(look.Height == 1.75f && look.Parts["Hair"] == appearance.Parts["Hair"], "身高字段和私有写入的外观表");
            var position = SaveMgr.Read<NpcPositionData>(owner, "Position");
            Check(position.IsPlaced && position.BirthOrder == 4_000_000_001 && position.TileId == tile,
                "内部写入的长序号与负轴坐标");
            var planes = SaveMgr.Read<Dictionary<PlaneId, Dictionary<TileId, int>>>(owner, "Planes");
            Check(planes[2][tile] == 7 && planes[4][tile] == 12, "位面编号与六边形坐标可同时作键");
            var bag = SaveMgr.Read<NpcBackpackData>(owner, "Backpack");
            Check(bag.Cells[(3, 2)].IsEquipCell && bag.PlacedCards[0].Position == new BackpackPosition(-1, 2) &&
                bag.PlacedCards[0].Rotation == BackpackRotation.Clockwise60 && bag.PendingWounds[73] == null,
                "背包坐标、格用途、转向和待腾位伤势");
            var cards = SaveMgr.Read<NpcCardData>(owner, "Cards");
            var path = SaveMgr.Read<NpcPracticeData>(owner, "Practice");
            Check(cards.AllCards.Count == 0 && cards.AllCardIds.SequenceEqual([73, 31]) &&
                path.CurrentRealmId == "realm" && path.NowGongFaCardIds.SequenceEqual([73, 31]), "持卡和选书按原顺序保存");
            var nodes = SaveMgr.Read<GongFaRewardData>(owner, "Rewards");
            Check(nodes.GetCandidates(2).SequenceEqual(["B", "A"]) && nodes.GetGrantedCardId(2) == 191,
                "候选顺序和历史发卡编号留在节点内");
            Check(SaveMgr.Read<CardBaseData>(owner, "Cost").ManaCost[ElementType.Dust] == 3, "保留扩展元素键");
        });
    }

    private static void InvalidRecords(string directory)
    {
        const string valid = "有效";
        const string npc = nameof(NpcMgr);
        const string held = nameof(NpcMgr.CardSystem);
        const string cards = nameof(CardMgr);
        const string identities = SaveMgr.CardRecords;
        WorldMgr.Save(directory, valid, 7, 11, 22);
        var model = SaveMgr.ReadFile(directory, valid);
        SaveMgr.WithRecords(model, true, () =>
        {
            // 先提交持有关系，再提交两张同定义的卡。历史奖励允许指向已失去的另一张卡。
            SaveMgr.Write(npc, held, new Dictionary<int, NpcCardData>
            {
                [11] = new() { AllCardIds = [42, 31], Field = [31], Reserve = [42] }
            });
            var reward = new GongFaRewardData();
            reward.GrantedCardIds.Add(0, 99);
            SaveMgr.Write(nameof(GongFaMgr), "Reward", reward);
            SaveMgr.Write(cards, identities, new Dictionary<int, SaveModel.CardRecord>
            {
                [31] = new() { DefineId = "sword", ParentCardId = 31 },
                [42] = new() { DefineId = "sword", ParentCardId = 42 }
            });
        });
        SaveMgr.WriteFile(directory, valid, model);

        void RejectFile(string name, SaveModel damaged, params string[] details)
        {
            SaveMgr.WriteFile(directory, name, damaged);
            var error = Reject<InvalidDataException>(() => WorldMgr.LoadRecords(directory, name));
            Check(details.All(text => error.Message.Contains(text, StringComparison.Ordinal)),
                $"{name} 应指出出错的数据，实际为 {error.Message}");
            Check(!WorldMgr.IsSavingOrLoading && SaveMgr.ListSlots(directory).Contains(name) &&
                WorldMgr.LoadRecords(directory, valid).ActiveNpcId == 11, $"{name} 保留文件，随后仍可读取有效档");
        }

        SaveMgr.WriteFile(directory, "不同标记", new SaveModel { Format = "future", World = model.World, Managers = model.Managers });
        File.WriteAllText(Path.Combine(directory, "无标记.save.json"), JsonSerializer.Serialize(new { model.World, model.Managers }));
        Check(WorldMgr.LoadRecords(directory, "不同标记").ActiveNpcId == 11 &&
            WorldMgr.LoadRecords(directory, "无标记").ActiveNpcId == 11,
            "世界数据有效时不用对齐格式标记，也允许省略标记");
        var duplicate = SaveMgr.ReadFile(directory, valid);
        using var repeated = JsonDocument.Parse("""
            {"31":{"DefineId":"sword","ParentCardId":31},"31":{"DefineId":"sword","ParentCardId":31}}
            """);
        duplicate.Managers[cards][identities] = repeated.RootElement;
        RejectFile("重复编号", duplicate, cards, identities, "重复", "31");
        var missing = SaveMgr.ReadFile(directory, valid);
        missing.Managers[cards].Remove(identities);
        RejectFile("缺表", missing, cards, identities);
        var incomplete = SaveMgr.ReadFile(directory, valid);
        incomplete.Managers[npc][held] = JsonSerializer.SerializeToElement(new Dictionary<int, object> { [11] = new { } });
        RejectFile("缺持卡字段", incomplete, npc, held, "11", "AllCardIds");
        var unknown = SaveMgr.ReadFile(directory, valid);
        unknown.Managers[cards][identities] = JsonSerializer.SerializeToElement(new Dictionary<int, SaveModel.CardRecord>
        {
            [31] = new() { DefineId = "unknown", ParentCardId = 31 }
        });
        RejectFile("缺定义", unknown, cards, "31", "unknown");
        var dangling = SaveMgr.ReadFile(directory, valid);
        dangling.Managers[npc][held] = JsonSerializer.SerializeToElement(
            new Dictionary<int, NpcCardData> { [11] = new() { AllCardIds = [97] } }, SaveJson.Options);
        RejectFile("悬空持卡", dangling, npc, "11", "97");
    }
}
