using System.Text.Json;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Battle;
using Xianxia.Client.Templates;
using Xianxia.Client.TemplateEditorChecks;

string workspace = Path.GetFullPath(args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? Path.Combine(AppContext.BaseDirectory, "../../../../../"));
string root = Path.Combine(workspace, "UnityWorld");
string output = Path.Combine(workspace, ".local-verification", "template-editor", Guid.NewGuid().ToString("N"));
int checks = 0;
void Check(bool condition, string message) { checks++; if (!condition) throw new Exception(message); }
void MustFail(Action action, string message) { bool failed = false; try { action(); } catch (InvalidDataException) { failed = true; } Check(failed, message); }

if (args.Contains("--audit-backpack-content"))
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    try { Environment.ExitCode = TemplateEditorValidationChecks.Audit(TemplateCatalog.Load(root)); }
    catch (Exception error) { Console.Error.WriteLine(error.Message); Environment.ExitCode = 1; }
    return;
}

var catalog = TemplateCatalog.Load(root);
if (!args.Contains("--tca-budget-only")) VerifyScanLayouts();
VerifyTcaEditor();
if (args.Contains("--tca-budget-only") || args.Contains("--scan-only")) return;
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
Check(draft.TryAddCard(catalog, "Ling_XuanRui", null, out _), "功法添加失败。");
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
using (var keywordJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Data", "KeywordDefines.json"))))
{
    var definedIds = keywordJson.RootElement.EnumerateArray().Select(word => word.GetProperty("ID").GetString()!);
    Check(keywordIds.ToHashSet(StringComparer.Ordinal).SetEquals(definedIds) && !keywordIds.Contains("FutureKeyword") &&
        catalog.GetKeyword("Shield")?.Script == "Equip_Shield.lua",
        "内置词表应完整读取声明，并能按 Shield 查到行为脚本。");
}
Check(TemplateEditorValidator.ValidateCard(newCard, catalog).Any(issue => issue.Code == "card.keyword" &&
    issue.Message.Contains("memory_only") && issue.Message.Contains("FutureKeyword")), "未知词定位到引用它的卡。");
var filter = new CardLibraryFilter { Keywords = new() { "FutureKeyword", "FaShu" }, Element = "Huo" };
Check(CardLibraryQuery.Search(cards, filter, catalog).Single().ID == "memory_only", "AND/混合元素检索失败。");
filter.Keywords.Remove("FutureKeyword"); filter.Keywords.Add("RemovedKeyword"); Check(CardLibraryQuery.Reconcile(filter, cards, keywordIds, catalog).Count == 1 && !filter.Keywords.Contains("RemovedKeyword"), "刷新筛选消失提示失败。");
filter.Clear(); filter.Element = CardLibraryFilter.NoCost;
Check(CardLibraryQuery.Search(cards, filter, catalog).All(c => c.ManaCost.Count == 0), "无灵元需求检索错误。");
VerifyShapes();
Console.WriteLine($"TEMPLATE_EDITOR_DATA_OK checks={checks} templates={catalog.Npcs.Count} cards={catalog.Cards.Count} output={output}");

void VerifyDantian(TemplateCatalog catalog)
{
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
        dantian.TryPlaceMainCard(catalog, "Ling_XuanRui", true, out _) && dantian.Entries.Count == 3 &&
        dantian.Entries.All(entry => entry.Position.HasValue && entry.CardDefineId != "bp_main_8x3"),
        "将新功法直接拖到有主功法的丹田时，原主功法退出装配");
}

void CopyTcaDefinitions(string data)
{
    // 采用时会从隔离目录重新读评分，不用主目录价格替代样本所在地的数据。
    foreach (string folder in new[] { "TcaCost", "Action", "Trigger", "Condition" })
    {
        Directory.CreateDirectory(Path.Combine(data, folder));
        foreach (string path in Directory.GetFiles(Path.Combine(root, "Data", folder), "*.json"))
            File.Copy(path, Path.Combine(data, folder, Path.GetFileName(path)));
    }
    File.Copy(Path.Combine(root, "Data", "GlobalSetting.json"), Path.Combine(data, "GlobalSetting.json"));
}

void VerifyScanLayouts()
{
    // 独立用已配对的功法验证同名卡、重排与试战快照，不替换旧 NPC 模板中的缺失引用。
    const string method = "Ling_WuXinLunZhuan";
    var draft = TemplateDraft.New(catalog, NpcTypes.NpcType.Human, "scan-roundtrip");
    draft.NpcFields.InitStat["ShenShi"] = 10;
    Check(draft.TryPlaceMainCard(catalog, method, true, out _) &&
        draft.TryAddCard(catalog, "bp_soul_reserve_pair", new(2, 1), out _, BackpackRotation.Clockwise60) &&
        draft.TryAddCard(catalog, "bp_soul_reserve_pair", new(3, 2), out _, BackpackRotation.Clockwise300),
        "同名卡分别摆放两个方向");
    var wheel = draft.GetLayout(catalog)!;
    var rings = StageBackpack.BuildScanBatches(wheel, catalog.GetCultivation(method)!, 1, out var order);
    Check(wheel.Center == new BackpackCell(2, 2) && order.Count == 19 &&
        rings.Select(batch => batch.Cells.Count).SequenceEqual([1, 6, 12]) &&
        order.Keys.All(cell => BackpackCoordinates.Distance(wheel.Center, cell) <= 2),
        "五行轮转功以丹田为中心，三批扫完正六边形的 19 格");
    draft.Entries.Reverse();
    var saved = TemplateDocumentConverter.ToDefinition(draft);
    var report = TemplateEditorValidator.Validate(saved, catalog);
    Check(report.IsValid && catalog.GetCultivation(saved.MainGongFaId)?.ScanMode == BackpackScanMode.Outward &&
        report.Layout?.ScanCenter == new BackpackCell(2, 2) &&
        saved.InitGongFa.Single().PlacementIndex == 3, "重排后按主卡条目取扫法与圆心");
    var reopened = TemplateDocumentConverter.FromDefinition(saved);
    Check(reopened.Entries.Select(e => (e.Position, e.Rotation)).SequenceEqual(draft.Entries.Select(e => (e.Position, e.Rotation))),
        "导出导入不合并同名卡朝向");
    var trial = TemplateTrialService.Freeze(catalog, saved, BattleParticipant.FromSnapshot(saved, "TeamB"));
    saved.VitalItemLayout = new() { PlacementIndices = [1, 1] };
    var invalid = TemplateEditorValidator.Validate(saved, catalog);
    Check(invalid.Issues.Any(issue => issue.Code == "vital.path") &&
        invalid.Issues.Any(issue => issue.Code == "vital.index" && issue.PlacementIndex == 1),
        "编辑器预检定位道途不符和重复的本命物条目");
    saved.VitalItemLayout = null;
    saved.InitCardPlacements[0].Key = "scan-missing-card";
    Check(trial.Participants.All(p => p.Definition!.InitCardPlacements[0].Rotation == BackpackRotation.Clockwise300 &&
        p.Definition.InitCardPlacements[0].Key == "bp_soul_reserve_pair") &&
        TemplateEditorValidator.Validate(saved, catalog).Issues.Any(issue => issue.Code == "card.missing" && issue.PlacementIndex == 1),
        "试战快照与草稿隔离，缺失卡定位到条目");
    Console.WriteLine("TEMPLATE_SCAN_LAYOUTS_OK");
}

void VerifyTcaEditor()
{
    var dataRoot = Path.Combine(output, "tca-budget");
    var data = Path.Combine(dataRoot, "Data");
    foreach (var folder in new[] { "Npc", "Card", "Practice/GongFa", "Equip", "Stat", "Shape" })
        Directory.CreateDirectory(Path.Combine(data, folder));
    CopyTcaDefinitions(data);
    File.Copy(Path.Combine(root, "Data", "KeywordDefines.json"), Path.Combine(data, "KeywordDefines.json"));
    File.Copy(Path.Combine(root, "Data", "Shape", "Basic.json"), Path.Combine(data, "Shape", "Basic.json"));
    File.Copy(Path.Combine(root, "Data", "Shape", "gongfa.json"), Path.Combine(data, "Shape", "gongfa.json"));
    var effectMgr = new TcaEffectMgr(dataRoot);
    if (!args.Contains("--scan-only")) VerifyTcaBudget(data, effectMgr);
    if (!args.Contains("--tca-budget-only")) VerifyScanAuthoring(TemplateCatalog.Load(dataRoot), effectMgr);
}

void VerifyTcaBudget(string data, TcaEffectMgr effectMgr)
{
    string dataRoot = Path.GetDirectoryName(data)!;
    var afterEdit = TemplateCatalog.Load(dataRoot);
    var newCards = Path.Combine(data, "Card", "NewCard.json");
    File.WriteAllText(newCards, "[]");
    var slash = new TcaSlot { Kind = APIType.Contest, TemplateId = "action_atk",
        Parameters = new() { ["Element"] = JsonSerializer.SerializeToElement("Jin"),
            ["PhysicalType"] = JsonSerializer.SerializeToElement("Zhan") } };
    var versions = effectMgr.DrawVariants(slash, ["2"], [new(2, 0, 0, 0, 0, 0), new(1, 0, 0, 1, 0, 0)]);
    var versionStore = new TcaSampleStore(Path.Combine(dataRoot, "variant-checks"));
    Check(versions.Count == 2 && versions.All(v => v.Result?.Score == 6), "两份同文案斩击");
    foreach (var row in versions)
    {
        var result = row.Result!;
        var def = new CardDefine { ID = "tca_variant_" + row.Cost.Jin, DisplayName = "金系斩击", SizeShape = row.ShapeId,
            ManaCost = row.Cost.ToManaCost(), Keywords = ["Active", "FaShu", "Contest"], Desc = TcaEffectText.Describe(result).Description };
        versionStore.Save(new TcaCardSample(Guid.NewGuid(), DateTimeOffset.UtcNow, def, result.Template, 6, null));
    }
    var previews = versionStore.Load(out var previewErrors);
    var over = TemplateJson.Clone(previews[0]);
    over.Card.SizeShape = "1";
    over.Card.ID = "tca_variant_over";
    versionStore.Save(over with { Id = Guid.NewGuid(), SuggestedScore = 1 });
    string untouched = File.ReadAllText(newCards);
    MustFail(() => TcaSampleStore.Adopt(afterEdit, over with { CurrentScore = 0 }), "不能通过保存分绕过超支");
    Check(untouched == File.ReadAllText(newCards) && versionStore.Load(out _).Count == 3, "超支校准样本保留，正式表不变");
    var shapeFile = Path.Combine(data, "Shape", "Basic.json");
    string originalShapes = File.ReadAllText(shapeFile);
    var repriced = JsonSerializer.Deserialize<ShapeDefine[]>(originalShapes, TemplateJson.Options)!;
    repriced.Single(s => s.ID == "2").Score = 2;
    File.WriteAllText(shapeFile, JsonSerializer.Serialize(repriced, TemplateJson.Options));
    MustFail(() => TcaSampleStore.Adopt(afterEdit, previews[0]), "采用必须按最新形状分复核");
    File.WriteAllText(shapeFile, originalShapes);
    Check(previewErrors.Count == 0 && previews.Count == 2 && previews.All(preview =>
        TcaSampleStore.Adopt(afterEdit, preview) && !TcaSampleStore.Adopt(afterEdit, preview)), "两份同文案样本独立采用且不可重复插入");
    var opened = TemplateCatalog.Load(dataRoot);
    Check(previews.All(preview => opened.GetCard(preview.Card.ID)?.ManaCost["Jin"] == preview.Card.ManaCost["Jin"] &&
        !File.Exists(Path.Combine(data, "Card", "Lua", preview.Card.ID + ".lua"))) &&
        !File.ReadAllText(newCards).Contains("\"Budget\""), "保留每份实际费用，不写预算或 Lua");

    Console.WriteLine($"TCA_BUDGET_EDITOR_OK checks={checks}");
}

void VerifyScanAuthoring(TemplateCatalog initial, TcaEffectMgr manager)
{
    // 共用预算检查的隔离目录，卡牌、功法和样本的写入都不接触正式数据。
    var result = manager.Evaluate(ShieldEffects());
    var reward = new CardDefine { ID = "tca_sample_check", DisplayName = "奖励", SizeShape = "1", Keywords = ["Passive"] };
    TemplateCardStore.Save(initial, reward);
    string folder = initial.DataRoot;
    var library = TemplateCatalog.Load(folder);
    var card = new CardDefine { ID = "scan-pair", DisplayName = "两格功法", SizeShape = "2",
        Desc = TcaEffectText.Describe(result).Description, Keywords = ["Passive", "GongFa"] };
    var method = new CultivationDefine
    {
        PathType = PracticePath.Ling, BackpackShape = "Wu5",
        Points = [new() { Type = CultivationPointType.Card, Threshold = 40, RefId = reward.ID }],
        BackpackLevels = [new() { Level = 2, BackpackShape = "Rect5" }]
    };
    MustFail(() => TemplateCardStore.Save(library, card, cultivation: method), "未选扫法不能保存");
    method.ScanMode = BackpackScanMode.Outward;
    method.BackpackLevels[0].BackpackShape = "2";
    MustFail(() => TemplateCardStore.Save(library, card, cultivation: method), "二级不能引用卡形");
    method.BackpackLevels[0].BackpackShape = "Rect5";
    library.AssertDiskUnchanged();
    TemplateCardStore.Save(library, card, cultivation: method);
    library = TemplateCatalog.Load(folder);
    var original = library.GetCultivation(card.ID)!;
    var edited = TemplateJson.Clone(original);
    var missing = library.GetShape("Wu5")!;
    missing.Cells.Remove(new(1, 0));
    bool blocked = false;
    try { TemplateCardStore.SaveShape(library, missing, missing.ID); }
    catch (InvalidOperationException ex) { blocked = ex.Message.Contains(card.ID); }
    Check(blocked, "共享形状不可删掉主卡需要的格");
    library.AssertDiskUnchanged();
    var copy = library.GetShape("Wu5")!;
    copy.ID = "1";
    MustFail(() => TemplateCardStore.SaveShape(library, copy, null), "不可重用卡形 ID");
    copy.ID = "cut";
    copy.Cells.Remove(new(-1, -2));
    var oldCatalog = library;
    library = TemplateCardStore.SaveShape(library, copy, null);
    MustFail(() => TemplateCardStore.SaveShape(oldCatalog, copy, null), "拒绝过期目录");
    Check(library.GetCultivation(card.ID)!.BackpackShape == "Wu5" && library.GetShape("Wu5")!.Cells.Count == 25 &&
        library.GetShape("cut")!.Cells.Count == 24, "另存不改变原形状和引用");
    edited.BackpackShape = copy.ID;
    var draft = TemplateJson.Clone(edited);
    var changed = TemplateJson.Clone(card);
    changed.SizeShape = "L3";
    var preview = TemplateCardStore.BuildCultivationLayout(changed, draft, library);
    Check(preview.MainCardCells.SequenceEqual([new(1, 1), new(2, 2), new(3, 2)]) &&
        preview.ScanCenter == new BackpackCell(2, 2), "L 形按折角对齐");
    var savedCard = library.GetCard(card.ID)!;
    TemplateCardStore.Save(library, savedCard, savedCard, edited, original);
    library = TemplateCatalog.Load(folder);
    var saved = library.GetCultivation(card.ID)!;
    Check(saved.GetBackpackDefinition(1, savedCard, library.GetShape) is { ValidCells.Count: 24, ScanCenter: { X: 2, Y: 2 } } first &&
        first.MainCardCells.SequenceEqual([new(2, 2), new(3, 2)]) && first.EquipmentCells.Single() == new BackpackCell(3, 0) &&
        saved.GetBackpackDefinition(2, savedCard, library.GetShape).ValidCells.Count == 25 &&
        saved.Points.Single() is { Threshold: 40, RefId: "tca_sample_check" }, "只换一级引用保留装备、二级与奖励");
    var sample = new TcaCardSample(Guid.NewGuid(), DateTimeOffset.UtcNow, card, result.Template, result.Score!.Value, null)
        { Cultivation = draft };
    var stale = TemplateJson.Clone(draft);
    stale.BackpackShape = "gone";
    MustFail(() => TcaSampleStore.Adopt(library, sample with { Cultivation = stale }), "失效样本不能采用");
    library.AssertDiskUnchanged();
    var empty = new ShapeDefine { ID = "hollow", Type = ShapeType.Card, Cells = [new(-1, 0), new(1, 0)] };
    var hollowCard = TemplateJson.Clone(card);
    hollowCard.SizeShape = empty.ID;
    Check(saved.GetBackpackDefinition(1, hollowCard, id => id == empty.ID ? empty : library.GetShape(id))
        .MainCardCells.SequenceEqual([new(1, 2), new(3, 2)]), "空心卡不补原点");
    var isolated = library.GetShape("Rect5")!;
    isolated.Cells.Remove(new(-1, -2));
    library = TemplateCardStore.SaveShape(library, isolated, isolated.ID);
    Check(saved.GetBackpackDefinition(2, card, library.GetShape).ValidCells.Count == 24 &&
        catalog.GetShape("Rect5")!.Cells.Count == 25, "两个离线目录的同名形状互不影响");
    TcaCardAutofillChecks.Run(library, result, sample, Check);
    library.AssertDiskUnchanged();
    edited.ScanMode = BackpackScanMode.LeftToRight;
    TemplateCardStore.Save(library, savedCard, savedCard, edited, saved);
    var straight = TemplateCatalog.Load(folder).GetCultivation(card.ID)!;
    Check(straight.ScanMode == BackpackScanMode.LeftToRight && straight.BackpackShape == "cut" && straight.BackpackLevels.Single().BackpackShape == "Rect5" &&
        straight.GetBackpackDefinition(1, savedCard, library.GetShape).ScanCenter == null,
        "只改扫法也落盘，直扫不携带圆心");
    Console.WriteLine($"SCAN_AUTHORING_OK checks={checks}");
}

static TcaTemplate ShieldEffects() => new()
{
    Effects = [new TcaEffect { Mode = TcaMode.TriggerConditionAction, Slots =
    [
        new() { Kind = APIType.Trigger, TemplateId = "OnRoundStart", Parameters =
            new() { ["Subject"] = JsonSerializer.SerializeToElement("Self") } },
        new() { Kind = APIType.Condition, TemplateId = "cond_backpack_mana_at_least", Parameters =
            new() { ["Minimum"] = JsonSerializer.SerializeToElement(2), ["ManaElement"] = JsonSerializer.SerializeToElement("Huo") } },
        new() { Kind = APIType.Action, TemplateId = "action_gain_shield", Parameters =
            new() { ["Domain"] = JsonSerializer.SerializeToElement("Target"), ["Amount"] = JsonSerializer.SerializeToElement(2) } }
    ] }]
};

void VerifyShapes()
{
    var dataRoot = Path.Combine(output, "shape-fixture");
    var data = Path.Combine(dataRoot, "Data");
    foreach (var directory in new[] { "Npc", "Card", "Practice/GongFa", "Equip", "Stat", "Shape" })
        Directory.CreateDirectory(Path.Combine(data, directory));
    ShapeDefine Board(string id, int w, int h, int cx, int cy)
    {
        var cells = from y in Enumerable.Range(0, h) from x in Enumerable.Range(0, w)
                    select new BackpackCell(x - (y >> 1) - cx + (cy >> 1), y - cy);
        return new ShapeDefine { ID = id, Type = ShapeType.Backpack, Cells = cells.ToList() };
    }
    var wide = Board("wide", 7, 4, 4, 1);
    wide.CellOverrides.Add(new() { X = 0, Y = 2, IsEquipCell = true });
    File.WriteAllText(Path.Combine(data, "Shape", "gongfa.json"),
        JsonSerializer.Serialize(catalog.BackpackShapes.Concat([wide, Board("large", 8, 5, 1, 1), Board("six", 6, 4, 1, 1),
            Board("narrow", 1, 4, 0, 1), Board("bar", 3, 1, 1, 0)]), TemplateJson.Options));
    var core = catalog.GetCard("Ling_XuanRui")!;
    File.WriteAllText(Path.Combine(data, "Card", "Shapes.json"), JsonSerializer.Serialize(new[]
    {
        core, catalog.GetCard("hun_frost_mind")!,
        new CardDefine { ID = "shape-l3", SizeShape = "L3", Keywords = ["Passive"] },
        new CardDefine { ID = "shape-one", SizeShape = "1", Keywords = ["Passive"] },
        new CardDefine { ID = "typo-card", SizeShape = "1", DisplayName = "误拼", Keywords = ["Passive", "Sheild"] },
        new CardDefine { ID = "shape-bad", SizeShape = "unknown", Keywords = ["Passive"] }
    }, TemplateJson.Options));
    File.WriteAllText(Path.Combine(data, "Shape", "Basic.json"),
        JsonSerializer.Serialize(new[]
        {
            catalog.GetShape("1"), catalog.GetShape("2"), catalog.GetShape("3"), catalog.GetShape("L3")
        }, TemplateJson.Options));
    File.WriteAllText(Path.Combine(data, "Practice", "GongFa", "Core.json"),
        JsonSerializer.Serialize(new[] { catalog.GetCultivation("Ling_XuanRui"), catalog.GetCultivation("hun_frost_mind") }, TemplateJson.Options));
    File.WriteAllText(Path.Combine(data, "Stat", "Stats.json"), JsonSerializer.Serialize(catalog.Stats, TemplateJson.Options));

    File.WriteAllText(Path.Combine(data, "ExtraElementDefines.json"), """[{"ID":"smoke-extra"}]""");
    // 独立目录可以扩充词表。编辑器只读定义，不需要可执行的 Lua 环境。
    var words = catalog.KeywordIds.Select(id => catalog.GetKeyword(id)!)
        .Append(new KeywordDefine { ID = "UnusedModKeyword", Script = "Fixture.Lua" })
        .Append(new KeywordDefine { ID = "FixtureMain", Script = "FixtureMain.lua", IsMain = true }).ToArray();
    File.WriteAllText(Path.Combine(data, "KeywordDefines.json"), JsonSerializer.Serialize(words));
    // 正式 bp_main_* 仅作被动卡使用。换盘验收需要两套独立的卡牌、功法和盘面。
    var swapBoards = new[] { Board("swap-6x5", 6, 5, 0, 0), Board("swap-8x3", 8, 3, 0, 0) };
    string[] swapIds = ["bp_main_6x5", "bp_main_8x3"];
    var swapCards = swapIds.Select(id => new CardDefine
    {
        ID = id, SizeShape = "1", Keywords = ["GongFa", "Passive"]
    }).Concat([catalog.GetCard("bp_attack")!, catalog.GetCard("bp_focus")!]);
    var swapMethods = swapIds.Select((id, i) => new CultivationDefine
    {
        ID = id, BackpackShape = swapBoards[i].ID, ScanMode = BackpackScanMode.TopDown, PathType = PracticePath.Ling
    });
    File.WriteAllText(Path.Combine(data, "Shape", "swap.json"), JsonSerializer.Serialize(swapBoards, TemplateJson.Options));
    File.WriteAllText(Path.Combine(data, "Card", "swap.json"), JsonSerializer.Serialize(swapCards, TemplateJson.Options));
    File.WriteAllText(Path.Combine(data, "Practice", "GongFa", "swap.json"), JsonSerializer.Serialize(swapMethods, TemplateJson.Options));
    var shapes = TemplateCatalog.Load(dataRoot);
    VerifyDantian(shapes);
    var threeCells = new CardLibraryFilter { Size = 3 };
    Check(CardLibraryQuery.Search(shapes.Cards, threeCells, shapes).Select(card => card.ID).SequenceEqual(["shape-l3"]),
        "卡库按本体占格筛选，排除扩展格和未知形状");
    Check(shapes.GetKeyword("UnusedModKeyword")?.Script == "Fixture.Lua" && catalog.GetKeyword("UnusedModKeyword") == null,
        "未被卡牌引用的 Mod 词仅出现在声明它的目录中。");
    var customMainCard = new CardDefine
    {
        ID = "fixture-main-card", SizeShape = "1", Keywords = ["FixtureMain", "UnusedModKeyword"], ManaCost = new() { ["Jin"] = 1 }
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
    var modCard = new CardDefine { ID = "mod-cost", SizeShape = "1", Keywords = ["Active", "FaShu"], ManaCost = new() { ["smoke-extra"] = 1 } };
    Check(CardLibraryQuery.UnavailableReason(modCard, shapes) == null &&
        CardLibraryQuery.UnavailableReason(modCard, catalog) != null,
        "独立 Mod 目录的扩展费用可识别且不污染其他目录");
    var fixture = TemplateDraft.New(shapes, NpcTypes.NpcType.Human, "shape-fixture");
    Check(fixture.TryAddCard(shapes, core.ID, null, out _) &&
        fixture.SetMainCard(shapes, fixture.Entries[0].EntryId, out _), "形状样例可选主功法");
    Check(fixture.TryAddCard(shapes, "shape-l3", new(2, 2), out _), "能从独立目录摆放 L 形");
    Check(fixture.TryAddCard(shapes, "shape-one", new(3, 1), out _), "缺角中可放一张单格横条");
    var single = fixture.Entries.Last();
    var cutBoard = shapes.GetShape("Rect5")!;
    cutBoard.Cells.Remove(new(1, -2));
    var isolatedRoot = Path.Combine(output, "shape-gap");
    // 只复制已有文件会丢掉空的 Npc 和 Equip 目录，导致独立目录还没进入缺格检查就被拒绝。
    foreach (string folder in Directory.EnumerateDirectories(data, "*", SearchOption.AllDirectories))
        Directory.CreateDirectory(Path.Combine(isolatedRoot, "Data", Path.GetRelativePath(data, folder)));
    foreach (string file in Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories))
    {
        string target = Path.Combine(isolatedRoot, "Data", Path.GetRelativePath(data, file));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target);
    }
    var gapCatalog = TemplateCardStore.SaveShape(TemplateCatalog.Load(isolatedRoot), cutBoard, cutBoard.ID);
    var gapDraft = TemplateJson.Clone(fixture);
    var gapReport = TemplateEditorValidator.Validate(TemplateDocumentConverter.ToDefinition(gapDraft), gapCatalog);
    Check(gapReport.Issues.Any(issue => issue.Code == "placement.outside") && !gapReport.IsValid &&
        gapDraft.SetMainCard(gapCatalog, gapDraft.MainEntryId!, out _) &&
        gapDraft.Entries.Single(e => e.EntryId == single.EntryId).Position == null &&
        !TemplateDocumentConverter.Validate(gapDraft, gapCatalog).IsValid, "缺格诊断保留条目，重排前拦截导出");
    Check(!fixture.TryMoveCard(shapes, single.EntryId, new(3, 2), out _) && single.Position == new BackpackPosition(3, 1),
        "真实占格重叠时保留原位置");
    Check(!fixture.TryAddCard(shapes, "shape-bad", new(5, 1), out var error) && error.Contains("unknown"),
        "拖入未知形状给出引用诊断");
    var ordinaryL3 = TemplateDocumentConverter.Validate(fixture, shapes);
    Check(ordinaryL3.IsValid && ordinaryL3.Template.OccupiedSp == core.GetShape(shapes.GetShape).Count + 3 + 1 &&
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
    // 三个扩展格均在原包外，最右一个与主包共边。归一化后左缘在第 5 列。
    Check(soul.TryAddCard(shapes, "shape-l3", new(-2, 3), out _) && soul.Entries[1].IsVital &&
        soul.MainBackpackOrigin == new BackpackPosition(5, 1), "向左拖到原主包外后归一化并认定本命");
    // 第二个 L3 的本体和扩展格都要留在原包内。
    Check(soul.TryAddCard(shapes, "shape-l3", new(6, 4), out var ordinaryError) && !soul.Entries[2].IsVital,
        "同名卡放在主包内仍为普通卡。" + ordinaryError);
    Check(soul.TryAddCard(shapes, "shape-one", new(1, 1), out _), "可以向新增扩展格放入普通卡");
    string vitalId = soul.Entries[1].EntryId;
    var positions = soul.Entries.ToDictionary(entry => entry.EntryId, entry => entry.Position);
    Check(!soul.TryMoveCard(shapes, vitalId, positions[vitalId]!.Value, out _, BackpackRotation.Clockwise60) &&
        soul.Entries.All(entry => entry.Position == positions[entry.EntryId]) &&
        soul.Entries.Find(entry => entry.EntryId == vitalId)!.Rotation == BackpackRotation.None, "本命物旋转撤走受占用的扩展格时原子回滚");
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
        "重排、保存、重开和导出保持同名卡的本命实例、合成格及偏移。" +
        string.Join("，", validation.Issues.Select(issue => issue.Message)));

    var authored = new CardDefine
    {
        ID = "authoring-l3", DisplayName = "回风斩", Desc = "发起 4 点斩击拼点", SizeShape = "L3",
        Rarity = 2, Keywords = ["Passive"], ManaCost = new() { ["smoke-extra"] = 1 }
    };
    string newCards = TemplateCardStore.Save(shapes, authored);
    var afterFirst = TemplateCatalog.Load(dataRoot);
    var savedCard = afterFirst.GetCard(authored.ID)!;
    Check(Path.GetFileName(newCards) == "NewCard.json" && savedCard.DisplayName == authored.DisplayName &&
        savedCard.Desc == authored.Desc &&
        savedCard.ManaCost["smoke-extra"] == 1 &&
        BackpackCoordinates.GetCells(new(3, 3), savedCard.GetShape(afterFirst.GetShape))
            .SequenceEqual(new BackpackCell[] { new(1, 1), new(2, 2), new(3, 2) }), "新卡使用标准定义和真实占格");
    var rotatedDraft = TemplateDraft.New(afterFirst, NpcTypes.NpcType.Human, "rotation-roundtrip");
    rotatedDraft.NpcFields.InitStat["ShenShi"] = 9;
    Check(rotatedDraft.TryPlaceMainCard(afterFirst, "Ling_XuanRui", true, out _) &&
        rotatedDraft.TryAddCard(afterFirst, savedCard.ID, new(1, 2), out _, BackpackRotation.Clockwise60) &&
        rotatedDraft.TryAddCard(afterFirst, savedCard.ID, new(4, 2), out _), "模板分别记录显式旋转和原始方向");
    var rotationTemplate = TemplateDocumentConverter.ToDefinition(rotatedDraft);
    Check(rotationTemplate.InitCardPlacements.Skip(1).Select(entry => entry.Rotation).SequenceEqual([BackpackRotation.Clockwise60, BackpackRotation.None]) &&
        TemplateEditorValidator.Validate(rotationTemplate, afterFirst).IsValid, "导出还原每个条目的最终朝向");
    rotationTemplate.InitCardPlacements[2].Rotation = (BackpackRotation)6;
    Check(TemplateEditorValidator.Validate(rotationTemplate, afterFirst).Issues
        .Any(issue => issue.FieldPath == "InitCardPlacements[2].Rotation"), "非法朝向预检定位到摆放条目");

    string firstContent = File.ReadAllText(newCards);
    using (var saved = JsonDocument.Parse(firstContent))
    {
        var row = saved.RootElement[0];
        Check(!row.EnumerateObject().Any(property => property.Name.Equals("Size", StringComparison.OrdinalIgnoreCase)),
            "制卡只保存形状引用，重开后从本体格派生占格");
        Check(!row.TryGetProperty("AmountMax", out _) && !row.TryGetProperty("StackMax", out _) &&
            savedCard is { AmountMax: 0, StackMax: 0 }, "机制默认值省略后仍按原值读取");
    }
    MustFail(() => TemplateCardStore.Save(afterFirst, authored), "已有 ID 不可覆盖");
    Check(File.ReadAllText(newCards) == firstContent, "重复保存保留原文件");

    var second = TemplateJson.Clone(authored);
    second.ID = "authoring-vital";
    second.Desc = "";
    second.AmountMax = 3;
    second.StackMax = 4;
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
    Check(afterSecond.GetCard(second.ID) is { SizeShape: "L3", Desc: "", AmountMax: 3, StackMax: 4 },
        "重开目录可读取空效果和显式配置的机制数值");

    string originalPath = Path.Combine(data, "Card", "MoveSource.json");
    File.WriteAllText(originalPath, """
        [
          {
            "ID": "move-fixture",
            "DisplayName": "待迁移卡牌",
            "desc": "固定效果文案",
            "SizeShape": "2",
            "Keywords": ["Passive"],
            "Tags": ["fixture"],
            "AmountMax": 4,
            "ModPayload": { "Extra": [3, 7] }
          },
          { "ID": "neighbor", "DisplayName": "同表相邻卡", "SizeShape": "1", "Keywords": ["Passive"] }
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
            movedCard.Tags.Single() == "fixture" && movedCard.AmountMax == 4,
            "迁移保留 Mod 字段与机制配置");
    }
    Check(afterMove.GetSource("Card", movedCard.ID)?.File == "Data/Card/NewCard.json" &&
        afterMove.GetSource("Card", "neighbor")?.File == "Data/Card/MoveSource.json" &&
        movedCard.DisplayName == modified.DisplayName && movedCard.Desc == modified.Desc && movedCard.Rarity == 2 &&
        movedCard.ManaCost["smoke-extra"] == 3 && movedCard.Keywords.Contains("UnusedModKeyword") &&
        movedCard.GetSize(afterMove.GetShape) == 2 && movedCard.SizeShape == "2", "同 ID 迁移，保留同表其他卡与原横条形状");
    var updatedCard = TemplateJson.Clone(movedCard);
    updatedCard.DisplayName = "原地再编辑";
    updatedCard.Desc = "更新后的效果";
    TemplateCardStore.Save(afterMove, updatedCard, movedCard);
    var afterUpdate = TemplateCatalog.Load(dataRoot);
    Check(afterUpdate.GetCard(movedCard.ID) is { DisplayName: "原地再编辑" } reedited &&
        reedited.Desc == updatedCard.Desc &&
        afterUpdate.Cards.Count == afterMove.Cards.Count, "更新制卡文件里的已有定义不重复追加");
    MustFail(() => TemplateCardStore.Save(afterUpdate, modified, originalCard), "旧表单不能覆盖已更新的卡牌");

    var gongfaCard = new CardDefine
    {
        ID = "authoring-gongfa", DisplayName = "三格功法", SizeShape = "L3", Keywords = ["Passive", "GongFa"]
    };
    var gongfa = new CultivationDefine { ScanMode = BackpackScanMode.TopDown, PathType = PracticePath.Ling, RealmLevel = 1, BackpackShape = "narrow" };
    MustFail(() => TemplateCardStore.Save(afterUpdate, gongfaCard), "新增功法卡必须同时提交功法定义");
    MustFail(() => TemplateCardStore.Save(afterUpdate, gongfaCard, cultivation: gongfa), "主功法形状越界应拒绝保存");
    afterUpdate.AssertDiskUnchanged();
    gongfa.BackpackShape = "six";
    TemplateCardStore.Save(afterUpdate, gongfaCard, cultivation: gongfa);
    var afterGongFa = TemplateCatalog.Load(dataRoot);
    string gongfaPath = Path.Combine(data, "Practice", "GongFa", "NewGongFa.json");
    var savedGongFa = afterGongFa.GetCultivation(gongfaCard.ID);
    Check(savedGongFa?.DisplayName == gongfaCard.DisplayName && savedGongFa.PathType == PracticePath.Ling &&
        afterGongFa.GetSource("Card", gongfaCard.ID)?.File == "Data/Card/NewCard.json" &&
        afterGongFa.GetSource("Practice/GongFa", gongfaCard.ID)?.File == "Data/Practice/GongFa/NewGongFa.json",
        "新卡与功法使用相同 ID，分别从两份文件重新加载");
    var gongfaDraft = TemplateDraft.New(afterGongFa, NpcTypes.NpcType.Human, "new-gongfa");
    Check(gongfaDraft.TryPlaceMainCard(afterGongFa, gongfaCard.ID, true, out _) &&
        gongfaDraft.GetLayout(afterGongFa) is { Width: 6, Height: 4 } &&
        gongfaDraft.Entries.Single().Position == new BackpackPosition(2, 2),
        "新功法生成 6×4 背包，L 形主功法占用对应的固定格");

    var turnedMethod = new CardDefine
    {
        ID = "authoring-horizontal-method", DisplayName = "横排功法", SizeShape = "3",
        Keywords = ["Passive", "GongFa"]
    };
    var narrow = new CultivationDefine { ScanMode = BackpackScanMode.TopDown, PathType = PracticePath.Ling, RealmLevel = 1, BackpackShape = "narrow" };
    MustFail(() => TemplateCardStore.Save(afterGongFa, turnedMethod, cultivation: narrow),
        "横三格功法按原始形状校验，竖窄背包无法容纳");
    TemplateCardStore.Save(afterGongFa, turnedMethod,
        cultivation: new CultivationDefine { ScanMode = BackpackScanMode.TopDown, PathType = PracticePath.Ling, RealmLevel = 1, BackpackShape = "bar" });
    afterGongFa = TemplateCatalog.Load(dataRoot);
    var horizontal = afterGongFa.GetCultivation(turnedMethod.ID)!.GetBackpackDefinition(1, turnedMethod, afterGongFa.GetShape);
    Check(horizontal.MainCardCells.SequenceEqual([new(0, 0), new(1, 0), new(2, 0)]), "新功法固定格按原始形状生成");
    var turnedDraft = TemplateDraft.New(afterGongFa, NpcTypes.NpcType.Human, "horizontal-method-test");
    Check(turnedDraft.TryPlaceMainCard(afterGongFa, turnedMethod.ID, true, out _) &&
        turnedDraft.Entries.Single().Rotation == BackpackRotation.None, "主功法锁定原始方向");

    if (OperatingSystem.IsWindows())
    {
        string previousCards = File.ReadAllText(newCards);
        string previousGongFa = File.ReadAllText(gongfaPath);
        gongfaCard.ID = "authoring-gongfa-retry";
        using var lockedGongFa = new FileStream(gongfaPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        bool rolledBack = false;
        try { TemplateCardStore.Save(afterGongFa, gongfaCard, cultivation: gongfa); }
        catch (IOException exception) { rolledBack = exception.Message.Contains("卡牌保存已撤回"); }
        Check(rolledBack && File.ReadAllText(newCards) == previousCards && File.ReadAllText(gongfaPath) == previousGongFa,
            "功法数据无法提交时，撤回卡牌文件并保留原功法条目");
    }

    string foreignCards = Path.Combine(data, "Card", "ForeignGongFa.json");
    string foreignCultivations = Path.Combine(data, "Practice", "GongFa", "ForeignGongFa.json");
    File.WriteAllText(foreignCards, """
        [{"ID":"existing-gongfa","DisplayName":"已有功法","SizeShape":"1","Keywords":["Passive","GongFa"]}]
        """);
    File.WriteAllText(foreignCultivations, """
        [{
          "ID":"existing-gongfa","ScanMode":"LeftToRight","PathType":"Ling","MaxPoint":100,
          "Points":[
            {"Threshold":20,"Type":"Modifier","StatModifiers":[{"StatId":"TiPo","Type":"Flat","Value":1}]},
            {"Threshold":20,"Type":"Modifier","StatModifiers":[{"StatId":"QiXue","Type":"Flat","Value":2}],"ModRewardNote":"keep"}
          ],
          "BackpackShape":"six",
          "BackpackLevels":[{"Level":2,"BackpackShape":"large","ModLevelNote":"keep"}],
          "ModBookNote":"keep"
        }]
        """);
    var beforeEdit = TemplateCatalog.Load(dataRoot);
    var beforeCard = beforeEdit.GetCard("existing-gongfa")!;
    var beforeCultivation = beforeEdit.GetCultivation(beforeCard.ID)!;
    var editedCard = TemplateJson.Clone(beforeCard);
    editedCard.DisplayName = "编辑已有功法";
    var editedCultivation = TemplateJson.Clone(beforeCultivation);
    editedCultivation.BackpackShape = "wide";
    var reward = new CultivationPointDefine { Threshold = 101, Type = CultivationPointType.Card, RefId = "shape-one" };
    editedCultivation.Points = [editedCultivation.Points[1], reward];
    MustFail(() => TemplateCardStore.Save(beforeEdit, editedCard, beforeCard, editedCultivation, beforeCultivation),
        "新增卡牌奖励不可超过修炼上限");
    reward.Threshold = 30;
    editedCultivation.BackpackShape = "missing";
    MustFail(() => TemplateCardStore.Save(beforeEdit, editedCard, beforeCard, editedCultivation, beforeCultivation),
        "未知形状拒绝修改");
    editedCultivation.BackpackShape = "wide";
    beforeEdit.AssertDiskUnchanged();

    if (OperatingSystem.IsWindows())
    {
        string previousCards = File.ReadAllText(newCards);
        string previousSource = File.ReadAllText(foreignCards);
        string previousCultivation = File.ReadAllText(foreignCultivations);
        using var locked = new FileStream(foreignCultivations, FileMode.Open, FileAccess.Read, FileShare.Read);
        bool rolledBack = false;
        try { TemplateCardStore.Save(beforeEdit, editedCard, beforeCard, editedCultivation, beforeCultivation); }
        catch (IOException exception) { rolledBack = exception.Message.Contains("卡牌保存已撤回"); }
        Check(rolledBack && File.ReadAllText(newCards) == previousCards && File.ReadAllText(foreignCards) == previousSource &&
            File.ReadAllText(foreignCultivations) == previousCultivation, "第三份功法表提交失败时，原卡表和制卡表一并恢复");
    }

    TemplateCardStore.Save(beforeEdit, editedCard, beforeCard, editedCultivation, beforeCultivation);
    var afterEdit = TemplateCatalog.Load(dataRoot);
    var editedGongFa = afterEdit.GetCultivation(beforeCard.ID)!;
    var editedLayout = editedGongFa.GetBackpackDefinition(1, editedCard, afterEdit.GetShape);
    Check(afterEdit.GetSource("Practice/GongFa", beforeCard.ID)?.File == "Data/Practice/GongFa/ForeignGongFa.json" &&
        afterEdit.GetCard(beforeCard.ID)?.DisplayName == editedCard.DisplayName &&
        editedGongFa.Points is [{ Type: CultivationPointType.Modifier, StatModifiers: [{ StatId: "QiXue", Value: 2 }] },
            { Threshold: 30, RefId: "shape-one" }],
        "功法按原文件更新，卡表迁移和修炼节点一起生效");
    using (var raw = JsonDocument.Parse(File.ReadAllText(foreignCultivations)))
        Check(editedLayout.Width == 7 && editedLayout.MainCardCells.Single() == new BackpackCell(4, 1) &&
            editedLayout.EquipmentCells.Single() == new BackpackCell(5, 3) && editedGongFa.GetBackpackDefinition(2, editedCard, afterEdit.GetShape).Width == 8 &&
            raw.RootElement[0].GetProperty("ModBookNote").GetString() == "keep" &&
            raw.RootElement[0].GetProperty("Points")[0].GetProperty("ModRewardNote").GetString() == "keep" &&
            raw.RootElement[0].GetProperty("BackpackLevels")[0].GetProperty("ModLevelNote").GetString() == "keep",
            "调整一级背包保留原锚点、特殊格、多级布局和扩展字段");
    MustFail(() => TemplateCardStore.Save(afterEdit, editedCard, afterEdit.GetCard(beforeCard.ID)!, editedCultivation, beforeCultivation),
        "过期功法表单不能覆盖已更新的定义");

    // 用真实制卡事务采用一份结构化样本，阻断 NewCard 的提交后再原样重试。
    CopyTcaDefinitions(data);
    var effectMgr = new TcaEffectMgr(dataRoot);
    var bleed = new TcaSlot { Kind = APIType.Action, TemplateId = "action_add_jin_debuff" };
    bleed.Parameters["Count"] = JsonSerializer.SerializeToElement(2);
    var bleedCard = new TcaTemplate { Effects = [new TcaEffect { Mode = TcaMode.Action, Slots = [bleed] }] };
    foreach (var (domain, expected) in new[] { ("Self", "获得出血2。"), ("Target", "对手获得出血2。") })
    {
        bleed.Parameters["Domain"] = JsonSerializer.SerializeToElement(domain);
        Check(TcaEffectText.Describe(effectMgr.Evaluate(bleedCard)).Description == expected,
            $"出血的最终效果应为「{expected}」");
    }
    var effects = ShieldEffects();
    var beforeEffects = effectMgr.Evaluate(effects);
    string beforeDescription = TcaEffectText.Describe(beforeEffects).Description;
    effects = TemplateJson.Clone(effects);
    effects.Effects[0].Slots[2].Parameters["Amount"] = JsonSerializer.SerializeToElement(3);
    var editedEffects = effectMgr.Evaluate(effects);
    var (description, outcomes) = TcaEffectText.Describe(editedEffects);
    // 轮首检查格上灵元的条件倍率为 0.75，给对手多一盾会再减 0.75 分。
    Check(beforeEffects.Complete && editedEffects.Complete && beforeEffects.Score == -1.5 && editedEffects.Score == -2.25 &&
        beforeDescription.Contains("对手获得🛡️2") && description.Contains("至少有2火灵元") &&
        description.Contains("对手获得🛡️3") && description.Contains("自己轮次开始时") &&
        editedEffects.Template.Effects[0].Slots[1].Parameters["ManaElement"].GetString() == "Huo" &&
        description.TrimEnd('。').EndsWith(outcomes.Single(), StringComparison.Ordinal),
        "工作台按模板标签和实参组成牌面，改档后全文、结尾和分数使用同一份草稿");
    var sampleCard = new CardDefine
    {
        ID = "tca_sample_check", DisplayName = "试制一式", SizeShape = "1", Keywords = ["Passive"], Desc = description
    };
    const string shieldRule = "减伤后的伤害先扣盾";
    Check(editedEffects.SlotResults[0][2].Explain?.Contains(shieldRule, StringComparison.Ordinal) == true &&
        !sampleCard.Desc.Contains(shieldRule, StringComparison.Ordinal) &&
        !JsonSerializer.SerializeToElement(sampleCard, TemplateJson.Options).TryGetProperty("Explain", out _),
        "素材解释可在工作台读取，卡面使用短描述，未填写的解释无需写入卡牌 JSON");
    var firstSample = new TcaCardSample(Guid.NewGuid(), DateTimeOffset.UtcNow, sampleCard, effects, editedEffects.Score!.Value, null)
    {
        OutcomeTexts = outcomes
    };
    var sampleDir = Path.Combine(dataRoot, "test-samples");
    var sampleStore = new TcaSampleStore(sampleDir);
    sampleStore.Save(firstSample);
    sampleStore.Save(firstSample with { SuggestedScore = 0 }, replace: true);
    sampleStore.Save(firstSample with { Id = Guid.NewGuid() });
    File.WriteAllText(Path.Combine(sampleDir, "damaged.json"), "{");
    var loadedSamples = sampleStore.Load(out var damage);
    Check(loadedSamples.Count == 2 && loadedSamples.Any(s => s.SuggestedScore == 0) && loadedSamples.Any(s => s.SuggestedScore == null)
        && damage.Count == 1 && damage[0].Contains("damaged.json"), "坏样本保留文件名，其他样本与零分可重开");
    string? duplicateSampleError = null;
    try { sampleStore.Save(firstSample); }
    catch (InvalidDataException failure) { duplicateSampleError = failure.Message; }
    Check(duplicateSampleError?.Contains($"{firstSample.Id:N}.json", StringComparison.Ordinal) == true &&
        sampleStore.Load(out _).Single(sample => sample.Id == firstSample.Id).SuggestedScore == 0,
        "写入失败须标明样本文件，保留已存的零分");
    string script = Path.Combine(data, "Card", "Lua", sampleCard.ID + ".lua");
    string priorCards = File.ReadAllText(newCards);
    if (OperatingSystem.IsWindows())
    {
        bool failed = false;
        using (new FileStream(newCards, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try { TcaSampleStore.Adopt(afterEdit, firstSample); }
            catch (IOException) { failed = true; }
        }
        Check(failed && File.ReadAllText(newCards) == priorCards, "NewCard 写入受阻时原卡表完整");
    }
    Check(TcaSampleStore.Adopt(afterEdit, firstSample) && !File.Exists(script) &&
        !TcaSampleStore.Adopt(afterEdit, firstSample), "采用只提交卡定义，无脚本也可以重复识别同一张卡");
    Check(loadedSamples.All(sample => sample.Card.Desc == description) &&
        TemplateCatalog.Load(dataRoot).GetCard(sampleCard.ID)?.Desc == description,
        "工作台拼出的全文随样本保存，并原样写进 NewCard 的 Desc");
    var conflicting = TemplateJson.Clone(sampleCard);
    conflicting.DisplayName = "同 ID 不同卡";
    MustFail(() => TcaSampleStore.Adopt(afterEdit, firstSample with { Card = conflicting }), "同 ID 不同定义报告冲突");
    Directory.CreateDirectory(Path.GetDirectoryName(script)!);
    const string independentScript = "-- 来自独立制卡流程的测试文件";
    File.WriteAllText(script, independentScript);
    Check(!TcaSampleStore.Adopt(afterEdit, firstSample) && File.ReadAllText(script) == independentScript,
        "重复采用不改动独立流程的同名脚本");

    var gongFaCard = TemplateJson.Clone(sampleCard);
    gongFaCard.ID = "tca_cultivation_check";
    gongFaCard.DisplayName = "试制功法";
    gongFaCard.Keywords.Add("GongFa");
    var gongFaSample = firstSample with
    {
        Id = Guid.NewGuid(),
        Card = gongFaCard,
        Cultivation = TemplateCardStore.PrepareNewCultivation(gongFaCard, new CultivationDefine
        {
            ScanMode = BackpackScanMode.TopDown, PathType = PracticePath.Wu, RealmLevel = 2, MaxPoint = 120, Completeness = 0.8f,
            BackpackShape = "six",
            Points = [new CultivationPointDefine { Type = CultivationPointType.Card, RefId = sampleCard.ID, Threshold = 40 }]
        }, TemplateCatalog.Load(dataRoot))
    };
    sampleStore.Save(gongFaSample);
    var loadedGongFa = sampleStore.Load(out _).Single(sample => sample.Id == gongFaSample.Id);
    Check(loadedGongFa.Cultivation is { PathType: PracticePath.Wu, RealmLevel: 2, MaxPoint: 120 },
        "功法样本重开保留已填写的属性");
    Check(TcaSampleStore.Adopt(afterEdit, loadedGongFa) && !TcaSampleStore.Adopt(afterEdit, loadedGongFa),
        "同一个功法样本可以采用并识别重复采用");
    var savedGongFaCatalog = TemplateCatalog.Load(dataRoot);
    var adoptedCultivation = savedGongFaCatalog.GetCultivation(gongFaCard.ID);
    Check(savedGongFaCatalog.GetCard(gongFaCard.ID)?.Keywords.Contains("GongFa") == true &&
        savedGongFaCatalog.GetSource("Practice/GongFa", gongFaCard.ID)?.File == "Data/Practice/GongFa/NewGongFa.json" &&
        adoptedCultivation is { DisplayName: "试制功法", BackpackShape: "six", Completeness: 0.8f } &&
        adoptedCultivation.Points.Single() is { Threshold: 40, RefId: "tca_sample_check" },
        "采用样本同时写入卡牌和同 ID 的正式功法，保留布局与奖励");
    var changedGongFa = TemplateJson.Clone(loadedGongFa.Cultivation!);
    changedGongFa.MaxPoint++;
    MustFail(() => TcaSampleStore.Adopt(afterEdit, loadedGongFa with { Cultivation = changedGongFa }),
        "同 ID 但功法属性不同的采用请求报告冲突");

    string unrelated = Path.Combine(sampleDir, "keep.txt");
    File.WriteAllText(unrelated, "不属于样本");
    Check(sampleStore.Clear(out var clearErrors) == 4 && clearErrors.Count == 0 &&
        sampleStore.Load(out var clearedLoadErrors).Count == 0 && clearedLoadErrors.Count == 0 && File.Exists(unrelated) &&
        !TcaSampleStore.Adopt(afterEdit, loadedGongFa),
        "清空会移除全部样本及损坏记录，只清理样本 JSON，已采用的卡牌与功法仍可读取");
    MustFail(() => sampleStore.Save(firstSample with { SuggestedScore = 10 }, replace: true),
        "清空后更新旧样本的建议分不会重新创建样本");

    File.WriteAllText(newCards, "{");
    MustFail(() => TemplateCardStore.Save(afterEdit, new CardDefine
    {
        ID = "authoring-failure", DisplayName = "无法写入", SizeShape = "L3", Keywords = ["Passive"]
    }), "损坏的 NewCard.json 不能被新卡覆盖");
    Check(File.ReadAllText(newCards) == "{", "写入失败保留损坏现场");
}
