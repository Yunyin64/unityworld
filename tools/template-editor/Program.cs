using System.Text.Json;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Templates;
using Xianxia.Client.TemplateEditorChecks;

string workspace = Path.GetFullPath(args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? Path.Combine(AppContext.BaseDirectory, "../../../../../"));
string root = Path.Combine(workspace, "UnityWorld");
string output = Path.Combine(workspace, ".local-verification", "template-editor", Guid.NewGuid().ToString("N"));
int checks = 0;
void Check(bool condition, string message) { checks++; if (!condition) throw new Exception(message); }
void MustFail(Action action, string message) { bool failed = false; try { action(); } catch (InvalidDataException) { failed = true; } Check(failed, message); }

var catalog = TemplateCatalog.Load(root);
TemplateEditorValidationChecks.Run(catalog);
Check(catalog.GetNpc("test_npc_a") != null && catalog.GetNpc("test_npc_b") != null, "原有对战模板缺失。");
Check(catalog.GetNpc("monster_wolf_0") != null, "灰狼目录丢失。");
catalog.AssertDiskUnchanged();
var detached = catalog.GetNpc("monster_wolf_0")!; detached.DisplayName = "不应污染目录";
Check(catalog.GetNpc("monster_wolf_0")!.DisplayName == "灰狼", "目录返回了共享可变定义。");
var session = new TemplateCatalogSession();
Check(session.Refresh(root), "目录加载失败。"); var previousCatalog = session.Current;
Check(!session.Refresh(Path.Combine(output, "missing")) && ReferenceEquals(previousCatalog, session.Current), "失败刷新未保留目录。");

// 无专属道途的模板允许两件装备同时提供招式，便于验证重排时的实例绑定。
var draft = TemplateDraft.New(catalog, NpcTypes.NpcType.Monster, "personal_roundtrip");
draft.NpcFields.DisplayName = "绑定往返样例";
draft.NpcFields.InitStat["ShenShi"] = 11; // 主功法 1 格，两把长剑各 2 格，六张招式各 1 格。
Check(draft.TryAddCard(catalog, "jin_fa", null, out _), "功法添加失败。");
Check(draft.SetMainCard(catalog, draft.Entries[0].EntryId, out _), "主功法选择失败。"); draft.Entries[0].GongFaProgress = 25;
Check(draft.TryAddCard(catalog, "card_fabao_jian", new(1, 1), out _), "第一把剑添加失败。");
var firstSword = draft.Entries.Last(); firstSword.EquipDefineId = "long_sword";
Check(draft.TryAddCard(catalog, "card_fabao_jian", new(3, 1), out _), "第二把剑添加失败。");
var secondSword = draft.Entries.Last(); secondSword.EquipDefineId = "long_sword";
Check(draft.TryAddCard(catalog, "card_form_ci", new(1, 2), out _), "第一把剑的刺添加失败。");
var child = draft.Entries.Last(); child.ParentEntryId = firstSword.EntryId;
Check(draft.TryAddCard(catalog, "card_form_zhan", new(2, 2), out _), "第一把剑的斩添加失败。");
draft.Entries.Last().ParentEntryId = firstSword.EntryId;
Check(draft.TryAddCard(catalog, "card_form_ge", new(1, 3), out _), "第一把剑的格添加失败。");
draft.Entries.Last().ParentEntryId = firstSword.EntryId;
Check(draft.TryAddCard(catalog, "card_form_ci", new(3, 2), out _), "第二把剑的刺添加失败。");
draft.Entries.Last().ParentEntryId = secondSword.EntryId;
Check(draft.TryAddCard(catalog, "card_form_zhan", new(4, 2), out _), "第二把剑的斩添加失败。");
draft.Entries.Last().ParentEntryId = secondSword.EntryId;
Check(draft.TryAddCard(catalog, "card_form_ge", new(4, 3), out _), "第二把剑的格添加失败。");
draft.Entries.Last().ParentEntryId = secondSword.EntryId;
Check(!draft.TryMoveCard(catalog, firstSword.EntryId, new(5, 1), out _) && firstSword.Position == new BackpackPosition(1, 1), "非法移动改变位置。");
draft.Entries.Reverse();
var report = TemplateDocumentConverter.Validate(draft, catalog);
Check(report.IsValid, string.Join(";", report.Issues.Select(i => i.Message)));
Check(report.Template.HpMax == 20 && report.Template.MpMax == 30 && report.Template.OccupiedSp == 11 && report.Template.SpMax == 11, "属性或装备占格预览错误。");
var store = new TemplateDraftStore(output, Path.Combine(root, "Data"));
string savedPath = store.Save(draft); draft.MarkDirty(); store.Save(draft);
Check(!draft.Dirty && File.Exists(savedPath + ".bak"), "保存未更新状态/保留备份。");
var loaded = store.Load(draft.DraftId);
Check(loaded.Entries.Single(e => e.EntryId == child.EntryId).ParentEntryId == firstSword.EntryId, "重排保存后父绑定变化。");
string exported = store.Export(loaded, catalog);
var imported = TemplateDraftStore.ImportText(File.ReadAllText(exported)).Single().Draft!;
var restored = TemplateDocumentConverter.ToDefinition(imported);
int childIndex = restored.InitCardPlacements.FindIndex(p => p.Key == "card_form_ci" && p.Value == new BackpackPosition(1, 2));
var parent = restored.InitCardPlacements[restored.InitCardPlacements[childIndex].ParentPlacementIndex!.Value - 1];
Check(parent.Key == "card_fabao_jian" && parent.Value == new BackpackPosition(1, 1), "标准导出/导入串父绑定。");
Check(restored.InitEquip.Count == 2 && restored.InitGongFa.Single().CurrentPoint == 25, "重复绑定或进度丢失。");

loaded.RemoveCard(catalog, firstSword.EntryId, out _); store.Save(loaded); loaded = store.Load(loaded.DraftId);
Check(!TemplateDocumentConverter.Validate(loaded, catalog).IsValid && loaded.Entries.Single(e => e.EntryId == child.EntryId).ParentEntryId == firstSword.EntryId, "悬空父关联未持久化为错误。");
MustFail(() => store.Export(loaded, catalog), "无效草稿被正式导出。");
var blank = TemplateDraft.New(catalog, NpcTypes.NpcType.Monster, "unfinished"); store.Save(blank);
Check(store.Load(blank.DraftId).Entries.Count == 0 && !TemplateDocumentConverter.Validate(blank, catalog).IsValid, "无效空草稿无法保存恢复。");
var malformed = catalog.GetNpc("test_npc_a")!;
malformed.InitEquip.Add(new InitEquipEntry { CardID = "card_fabao_jian", EquipID = "long_sword", PlacementIndex = 999 });
var malformedDraft = TemplateDocumentConverter.FromDefinition(malformed); store.Save(malformedDraft);
Check(store.Load(malformedDraft.DraftId).UnresolvedBindings.Count == 1 && !TemplateDocumentConverter.Validate(malformedDraft, catalog).IsValid, "错误原绑定丢失。");
Check(TemplateDraftStore.ImportText("{\"ID\":\"unknown\",\"Mystery\":3}")[0].Error != null, "未知字段被忽略。");
Check(TemplateDraftStore.ImportText("{\"SchemaVersion\":2}")[0].Error != null, "未知版本被忽略。");
var copied = TemplateDocumentConverter.Copy(draft, "copied");
Check(copied.DraftId != draft.DraftId && !copied.Entries.Select(e => e.EntryId).Intersect(draft.Entries.Select(e => e.EntryId)).Any(), "复制未重建身份。");
Check(TemplateDocumentConverter.Validate(copied, catalog).IsValid, "复制重映射绑定失败。");
MustFail(() => store.Export(copied, catalog, Path.Combine(root, "Data", "should-not-write.json")), "允许覆盖正式 Data。");

var newCard = catalog.GetCard("card_jin_slash")!; newCard.ID = "memory_only"; newCard.Keywords.Add("FutureKeyword"); newCard.ManaCost = new() { ["Jin"] = 1, ["Huo"] = 1 };
var cards = catalog.Cards.Concat(new[] { newCard }).ToArray();
var keywordIds = catalog.KeywordIds;
Check(keywordIds.Count == 28 && !keywordIds.Contains("FutureKeyword") && catalog.GetKeyword("Shield")?.Script == "Equip_Shield.lua",
    "内置词表应包含 28 个声明，并能按 Shield 查到行为脚本。");
Check(TemplateEditorValidator.ValidateCard(newCard, catalog).Any(issue => issue.Code == "card.keyword" &&
    issue.Message.Contains("memory_only") && issue.Message.Contains("FutureKeyword")), "未知词定位到引用它的卡。");
var filter = new CardLibraryFilter { Keywords = new() { "FutureKeyword", "FaShu" }, Element = "Huo" };
Check(CardLibraryQuery.Search(cards, filter, catalog).Single().ID == "memory_only", "AND/混合元素检索失败。");
filter.Keywords.Remove("FutureKeyword"); filter.Keywords.Add("RemovedKeyword"); Check(CardLibraryQuery.Reconcile(filter, cards, keywordIds).Count == 1 && !filter.Keywords.Contains("RemovedKeyword"), "刷新筛选消失提示失败。");
filter.Clear(); filter.Element = CardLibraryFilter.NoCost;
Check(CardLibraryQuery.Search(cards, filter, catalog).All(c => c.ManaCost.Count == 0), "无灵元需求检索错误。");
var dantian = TemplateDraft.New(catalog, NpcTypes.NpcType.Human, "dantian-drop");
Check(dantian.TryPlaceMainCard(catalog, "bp_main_6x5", true, out _) &&
    dantian.GetLayout(catalog) is { Width: 6, Height: 5 }, "丹田按拖入的主功法生成 6×5 格盘");
Check(dantian.TryAddCard(catalog, "bp_attack", new(2, 2), out _) &&
    dantian.TryAddCard(catalog, "bp_focus", new(6, 5), out _), "在格盘就位的两张卡分别用于验证原位恢复和越界");
string removedMain = dantian.MainEntryId!;
Check(dantian.RemoveCard(catalog, removedMain, out _) && dantian.GetLayout(catalog) == null &&
    dantian.Entries.Count == 2 && dantian.Entries.All(entry => entry.Position.HasValue),
    "右键取下旧主功法，收起格盘并保留其余卡的摆位");
Check(!dantian.TryPlaceMainCard(catalog, "bp_attack", true, out _) && dantian.MainEntryId == null && dantian.Entries.Count == 2,
    "普通卡拖到空丹田时保留原草稿");
Check(dantian.TryPlaceMainCard(catalog, "bp_main_8x3", true, out _) &&
    dantian.GetLayout(catalog) is { Width: 8, Height: 3 } &&
    dantian.Entries.Single(entry => entry.Position == null).CardDefineId == "bp_focus" &&
    dantian.Entries.Single(entry => entry.CardDefineId == "bp_attack").Position == new BackpackPosition(2, 2),
    "更换到 8×3 格盘后，只有越界卡进入未放置列表");
Check(dantian.TryMoveCard(catalog, dantian.Entries.Single(entry => entry.CardDefineId == "bp_focus").EntryId, new(3, 2), out _) &&
    dantian.TryPlaceMainCard(catalog, "jin_fa", true, out _) && dantian.Entries.Count == 3 &&
    dantian.Entries.All(entry => entry.Position.HasValue && entry.CardDefineId != "bp_main_8x3"),
    "将新功法直接拖到有主功法的丹田时，原主功法退出装配");
VerifyShapes();
Console.WriteLine($"TEMPLATE_EDITOR_DATA_OK checks={checks} templates={catalog.Npcs.Count} cards={catalog.Cards.Count} output={output}");

void VerifyShapes()
{
    var dataRoot = Path.Combine(output, "shape-fixture");
    var data = Path.Combine(dataRoot, "Data");
    foreach (var directory in new[] { "Npc", "Card", "Practice/GongFa", "Equip", "Stat", "Shape" })
        Directory.CreateDirectory(Path.Combine(data, directory));
    var core = catalog.GetCard("jin_fa")!;
    File.WriteAllText(Path.Combine(data, "Card", "Shapes.json"), JsonSerializer.Serialize(new[]
    {
        core, catalog.GetCard("hun_frost_mind")!,
        new CardDefine { ID = "shape-l3", Size = 3, SizeShape = "L3", Keywords = ["Passive"] },
        new CardDefine { ID = "shape-one", Keywords = ["Passive"] },
        new CardDefine { ID = "typo-card", DisplayName = "误拼", Keywords = ["Passive", "Sheild"] },
        new CardDefine { ID = "shape-bad", Size = 3, SizeShape = "unknown", Keywords = ["Passive"] }
    }, TemplateJson.Options));
    File.WriteAllText(Path.Combine(data, "Shape", "Basic.json"),
        JsonSerializer.Serialize(new[] { catalog.GetShape("L3") }, TemplateJson.Options));
    File.WriteAllText(Path.Combine(data, "Practice", "GongFa", "Core.json"),
        JsonSerializer.Serialize(new[] { catalog.GetCultivation("jin_fa"), catalog.GetCultivation("hun_frost_mind") }, TemplateJson.Options));
    File.WriteAllText(Path.Combine(data, "Stat", "Stats.json"), JsonSerializer.Serialize(catalog.Stats, TemplateJson.Options));

    File.WriteAllText(Path.Combine(data, "ExtraElementDefines.json"), """[{"ID":"smoke-extra"}]""");
    // 独立目录可以扩充词表。编辑器只读定义，不需要可执行的 Lua 环境。
    var words = catalog.KeywordIds.Select(id => catalog.GetKeyword(id)!)
        .Append(new KeywordDefine { ID = "UnusedModKeyword", Script = "Fixture.Lua" })
        .Append(new KeywordDefine { ID = "FixtureMain", Script = "FixtureMain.lua", IsMain = true }).ToArray();
    File.WriteAllText(Path.Combine(data, "KeywordDefines.json"), JsonSerializer.Serialize(words));
    var shapes = TemplateCatalog.Load(dataRoot);
    Check(shapes.GetKeyword("UnusedModKeyword")?.Script == "Fixture.Lua" && catalog.GetKeyword("UnusedModKeyword") == null,
        "未被卡牌引用的 Mod 词仅出现在声明它的目录中。");
    var customMainCard = new CardDefine
    {
        ID = "fixture-main-card", Keywords = ["FixtureMain", "UnusedModKeyword"], ManaCost = new() { ["Jin"] = 1 }
    };
    Check(shapes.GetKeyword("FixtureMain")?.IsMain == true && shapes.GetKeyword("UnusedModKeyword")?.IsMain == false &&
        !TemplateEditorValidator.ValidateCard(customMainCard, shapes).Any(issue => issue.Code == "card.main"),
        "离线词表应识别扩展主词及其附加词。");
    var detachedKeyword = shapes.GetKeyword("FixtureMain")!;
    detachedKeyword.IsMain = false;
    Check(shapes.GetKeyword("FixtureMain")?.IsMain == true, "可编辑的定义副本不能改写已加载目录。");
    customMainCard.Keywords.Add("Active");
    Check(TemplateEditorValidator.ValidateCard(customMainCard, shapes).Any(issue => issue.Code == "card.main" &&
        issue.Message.Contains("FixtureMain") && issue.Message.Contains("Active")), "扩展主词与内置主词并用应报冲突。");
    var typo = shapes.GetCard("typo-card")!;
    Check(!shapes.KeywordIds.Contains("Sheild") && CardLibraryQuery.UnavailableReason(typo, shapes)?.Contains("Sheild") == true,
        "卡上已存在的错词不会进入制卡菜单，错误保留在引用它的卡上。");
    typo.ID = "new-typo";
    MustFail(() => TemplateCardStore.Save(shapes, typo), "含未知关键词的新卡不能保存。");
    var modCard = new CardDefine { ID = "mod-cost", Keywords = ["Active", "FaShu"], ManaCost = new() { ["smoke-extra"] = 1 } };
    Check(CardLibraryQuery.UnavailableReason(modCard, shapes) == null &&
        CardLibraryQuery.UnavailableReason(modCard, catalog) != null,
        "独立 Mod 目录的扩展费用可识别且不污染其他目录");
    var fixture = TemplateDraft.New(shapes, NpcTypes.NpcType.Human, "shape-fixture");
    Check(fixture.TryAddCard(shapes, core.ID, null, out _) &&
        fixture.SetMainCard(shapes, fixture.Entries[0].EntryId, out _), "形状样例可选主功法");
    Check(fixture.TryAddCard(shapes, "shape-l3", new(2, 1), out _), "能从独立目录摆放 L 形");
    Check(fixture.TryAddCard(shapes, "shape-one", new(3, 1), out _), "缺角中可放一张单格横条");
    var single = fixture.Entries.Last();
    Check(!fixture.TryMoveCard(shapes, single.EntryId, new(3, 2), out _) && single.Position == new BackpackPosition(3, 1),
        "真实占格重叠时保留原位置");
    Check(!fixture.TryAddCard(shapes, "shape-bad", new(5, 1), out var error) && error.Contains("unknown"),
        "拖入未知形状给出引用诊断");
    var ordinaryL3 = TemplateDocumentConverter.Validate(fixture, shapes);
    Check(ordinaryL3.IsValid && ordinaryL3.Template.OccupiedSp == core.Size + 3 + 1 &&
        ordinaryL3.Template.Layout is { } ordinaryLayout && ordinaryLayout.ValidCells.All(cell => !cell.IsExpansionCell),
        "普通 L3 只占本体三格，当前背包无扩展格");
    fixture.Entries.Add(new TemplateCardEntry { CardDefineId = "shape-bad", Position = new(5, 1) });
    var shapeStore = new TemplateDraftStore(Path.Combine(output, "shape-drafts"), data);
    shapeStore.Save(fixture);
    var restored = shapeStore.Load(fixture.DraftId);
    Check(restored.Entries.Last().CardDefineId == "shape-bad" &&
        TemplateDocumentConverter.Validate(restored, shapes).Issues.Any(i => i.Code == "card.shape" && i.Message.Contains("unknown")),
        "无效形状草稿可保存重开并保留结构化诊断");

    var soul = TemplateDraft.New(shapes, NpcTypes.NpcType.Human, "soul-fixture");
    soul.NpcFields.InitStat["ShenShi"] = 10;
    Check(soul.TryAddCard(shapes, "hun_frost_mind", null, out _) && soul.SetMainCard(shapes, soul.Entries[0].EntryId, out _),
        "魂修模板可以选择主功法");
    Check(soul.TryAddCard(shapes, "shape-l3", new(-2, 2), out _) && soul.Entries[1].IsVital &&
        soul.MainBackpackOrigin == new BackpackPosition(4, 1), "向左拖到原主包外后归一化并认定本命");
    Check(soul.TryAddCard(shapes, "shape-l3", new(4, 2), out _) && !soul.Entries[2].IsVital,
        "同名卡放在主包内仍为普通卡");
    Check(soul.TryAddCard(shapes, "shape-one", new(1, 1), out _), "可以向新增扩展格放入普通卡");
    string vitalId = soul.Entries[1].EntryId;
    var positions = soul.Entries.ToDictionary(entry => entry.EntryId, entry => entry.Position);
    Check(!soul.RemoveCard(shapes, vitalId, out _) && soul.Entries.All(entry => entry.Position == positions[entry.EntryId]),
        "移除有占用扩展格的本命物时保留原布局");
    soul.Entries.Reverse();
    shapeStore.Save(soul);
    var reloaded = shapeStore.Load(soul.DraftId);
    var definition = TemplateDocumentConverter.ToDefinition(reloaded);
    var validation = TemplateEditorValidator.Validate(definition, shapes);
    Check(validation.IsValid && validation.Path == PracticePath.Hun && validation.Layout is { } vitalLayout &&
        vitalLayout.ValidCells.Count == 31 && vitalLayout.ValidCells.Count(cell => cell.IsExpansionCell) == 3 &&
        validation.OccupiedSp == 8 &&
        definition.VitalItemLayout?.PlacementIndices.Single() == reloaded.Entries.FindIndex(entry => entry.EntryId == vitalId) + 1 &&
        TemplateDocumentConverter.FromDefinition(definition).Entries.Count(entry => entry.IsVital) == 1,
        "重排、保存、重开和导出保持同名卡的本命实例、合成格及偏移");

    var authored = new CardDefine
    {
        ID = "authoring-l3", DisplayName = "回风斩", Desc = "制卡测试", Size = 3, SizeShape = "L3",
        Rarity = 2, Cooldown = 12.5f, Keywords = ["Passive"], ManaCost = new() { ["smoke-extra"] = 1 }
    };
    string newCards = TemplateCardStore.Save(shapes, authored);
    var afterFirst = TemplateCatalog.Load(dataRoot);
    var savedCard = afterFirst.GetCard(authored.ID)!;
    Check(Path.GetFileName(newCards) == "NewCard.json" && savedCard.DisplayName == authored.DisplayName &&
        savedCard.Cooldown == 12.5f && savedCard.ManaCost["smoke-extra"] == 1 &&
        BackpackCoordinates.GetCells(new(2, 2), savedCard.GetShape(afterFirst.GetShape))
            .SequenceEqual(new BackpackCell[] { new(1, 1), new(1, 2), new(2, 2) }), "新卡使用标准定义和真实占格");
    string firstContent = File.ReadAllText(newCards);
    MustFail(() => TemplateCardStore.Save(afterFirst, authored), "已有 ID 不可覆盖");
    Check(File.ReadAllText(newCards) == firstContent, "重复保存保留原文件");

    var second = TemplateJson.Clone(authored);
    second.ID = "authoring-vital";
    bool TrySaveSecond()
    {
        try { TemplateCardStore.Save(afterFirst, second); return true; }
        catch (InvalidDataException) { return false; }
    }
    Task<bool>[] writes = [Task.Run(TrySaveSecond), Task.Run(TrySaveSecond)];
    Task.WaitAll(writes);
    Check(writes.Count(write => write.Result) == 1, "同时保存同 ID 时只提交一次");
    using (var cards = JsonDocument.Parse(File.ReadAllText(newCards)))
        Check(cards.RootElement.GetArrayLength() == 2, "追加卡牌保留之前的条目");
    var afterSecond = TemplateCatalog.Load(dataRoot);
    Check(afterSecond.GetCard(second.ID)?.SizeShape == "L3", "重开目录读到追加的新卡");

    string originalPath = Path.Combine(data, "Card", "MoveSource.json");
    File.WriteAllText(originalPath, """
        [
          {
            "ID": "move-fixture",
            "DisplayName": "待迁移卡牌",
            "Size": 2,
            "Cooldown": 81,
            "Keywords": ["Passive"],
            "Tags": ["fixture"],
            "MaxUsesPerRound": 4,
            "ModPayload": { "Extra": [3, 7] }
          },
          { "ID": "neighbor", "Keywords": ["Passive"] }
        ]
        """);
    var beforeMove = TemplateCatalog.Load(dataRoot);
    var originalCard = beforeMove.GetCard("move-fixture")!;
    var modified = TemplateJson.Clone(originalCard);
    modified.DisplayName = "迁移成功";
    modified.Desc = "编辑基础属性";
    modified.Rarity = 2;
    modified.ManaCost["smoke-extra"] = 3;
    modified.Keywords.Add("UnusedModKeyword");
    modified.Cooldown = 0; // CD 不属于制卡表单，保存已有卡时不应覆盖它。

    if (OperatingSystem.IsWindows())
    {
        string previousDestination = File.ReadAllText(newCards);
        string previousSource = File.ReadAllText(originalPath);
        using var lockedSource = new FileStream(originalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        bool rolledBack = false;
        try { TemplateCardStore.Save(beforeMove, modified, originalCard); }
        catch (IOException exception) { rolledBack = exception.Message.Contains("迁移已撤回"); }
        Check(rolledBack && File.ReadAllText(newCards) == previousDestination &&
            File.ReadAllText(originalPath) == previousSource, "无法替换原卡表时还原制卡文件和源定义");
    }

    TemplateCardStore.Save(beforeMove, modified, originalCard);
    var afterMove = TemplateCatalog.Load(dataRoot);
    var movedCard = afterMove.GetCard(modified.ID)!;
    using (var cards = JsonDocument.Parse(File.ReadAllText(newCards)))
    {
        var movedRecord = cards.RootElement.EnumerateArray().Single(value => value.GetProperty("ID").GetString() == modified.ID);
        Check(movedRecord.GetProperty("ModPayload").GetProperty("Extra")[1].GetInt32() == 7 &&
            movedCard.Tags.Single() == "fixture" && movedCard.MaxUsesPerRound == 4 && movedCard.Cooldown == 81,
            "迁移保留 Mod 字段、机制配置和隐藏的原 CD");
    }
    Check(afterMove.GetSource("Card", movedCard.ID)?.File == "Data/Card/NewCard.json" &&
        afterMove.GetSource("Card", "neighbor")?.File == "Data/Card/MoveSource.json" &&
        movedCard.DisplayName == modified.DisplayName && movedCard.Desc == modified.Desc && movedCard.Rarity == 2 &&
        movedCard.ManaCost["smoke-extra"] == 3 && movedCard.Keywords.Contains("UnusedModKeyword") &&
        movedCard.Size == 2 && movedCard.SizeShape == "", "同 ID 迁移，保留同表其他卡与原横条形状");
    var updatedCard = TemplateJson.Clone(movedCard);
    updatedCard.DisplayName = "原地再编辑";
    TemplateCardStore.Save(afterMove, updatedCard, movedCard);
    var afterUpdate = TemplateCatalog.Load(dataRoot);
    Check(afterUpdate.GetCard(movedCard.ID)?.DisplayName == "原地再编辑" &&
        afterUpdate.Cards.Count == afterMove.Cards.Count, "更新制卡文件里的已有定义不重复追加");
    MustFail(() => TemplateCardStore.Save(afterUpdate, modified, originalCard), "旧表单不能覆盖已更新的卡牌");

    File.WriteAllText(newCards, "{");
    MustFail(() => TemplateCardStore.Save(afterUpdate, new CardDefine
    {
        ID = "authoring-failure", DisplayName = "无法写入", SizeShape = "L3", Size = 3, Keywords = ["Passive"]
    }), "损坏的 NewCard.json 不能被新卡覆盖");
    Check(File.ReadAllText(newCards) == "{", "写入失败保留损坏现场");
}
