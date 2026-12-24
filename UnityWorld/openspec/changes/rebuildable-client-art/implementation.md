# 美术重建实施记录

本次仅改客户端、美术资源和相关维护工具。下列说明只涵盖美术相关改动，工作区中其他玩法和后端改动独立维护。

## 交付入口

- [功能要求](../../../../tools/art/requirements.json)、[玩法定义](../../../../tools/art/definitions.json)、[当代绑定](../../../../tools/art/current.json)和[工作流程](../../../../tools/art/README.md)。
- [整代清空与恢复](../../../../tools/art.py)、[静态盘点](../../../../tools/art_inventory.py)和[索引构建](../../../../tools/build_art_manifest.py)。
- [主题配置](../../../../assets/presentation/ui_theme.json)、[派生样式](../../../../assets/presentation/ui/)、[公共图片](../../../../assets/art/ui/common/)、[界面映射](../../../../assets/presentation/ui_visuals.json)、[配色](../../../../assets/presentation/ui_colors.json)及[访问入口](../../../../scripts/client/ui/UiPalette.cs)。
- [丹田标记](../../../../assets/art/ui/loadout/method_slot.png)、[修炼区域](../../../../assets/art/ui/practice/field.png)、[妖兽动作](../../../../assets/art/battle/poses/creature.png)、[月相及招式](../../../../assets/art/ui/icons/indicators.svg)、[费用状态](../../../../assets/art/ui/icons/costs.svg)和[招式反馈](../../../../assets/art/battle/feedback.svg)。

## 本轮核对

本次按工作区做静态盘点。共 121 项功能和 549 个玩法定义，44 个场景中包含 4 个测试页。受管文件共 607 份，含 398 张图片。没有发现确定的静态错误。两份预留原件在当代绑定表里单独标明，一份是未查到正式引用的背景，另一份是水府候选图。原件均保留。

| 核对对象 | 专用映射 | 共用表现 | 无须单独表现 |
|---|---:|---:|---:|
| 卡牌 | 11 | 348 | 0 |
| 战斗状态 | 2 | 119 | 0 |
| 地形 | 26 | 5 | 0 |
| 地标 | 14 | 6 | 0 |
| 行为 | 0 | 13 | 0 |
| 战外人物修正、地块修正 | 0 | 0 | 5 |

本代分配按当前渲染入口确定，下一代可以重新拆分。通用卡面按名称、费用和真实占格识别。五个地形使用图例，六个地标共用标记。共用卡面的既有定义不再误报缺图，专用图缺失或未知牌仍会打印诊断。

清空仅预览。实际清空、备份恢复、编译、游戏运行和视觉回归未执行。每日定时调度未启用。检查只根据本轮登记的玩法目录和能识别的代码调用判断覆盖。场景锚点、布局、核心诊断数据、旧记录、作者包和 Mod 仍会保留，交接只提供干净的功能清单及新参考。

## 资源改动

- 首页、战斗和编辑器的三份主题由同一套 [控件规则](../../../../assets/presentation/ui_theme.json) 派生。原来散在场景中的颜色、字号、裁切、图片地址、渐变和模型材质已经移出。44 个场景只剩一个与交互有关的内置 ButtonGroup。字号和配色的直接写入、额外自绘及主题偏离会报错。
- [地图标记](../../../../assets/art/ui/exploration/markers.svg) 用于通用地标、目的地和范围效果。[扫描中心](../../../../assets/art/ui/icons/scan_origin.svg) 用于卡牌详情、配装和功法编辑。功能和命中不再绑定原先的装饰几何。
- [两个动作库](../../../../assets/presentation/actors/) 各自收纳 16 个可替换姿态。[山门](../../../../assets/art/exploration/terrain3d/gate.glb)、[亭](../../../../assets/art/exploration/terrain3d/pavilion.glb) 与 [地表物件](../../../../assets/art/exploration/terrain3d/scenery.glb) 取代固定几何生成。树干和树叶继续分批绘制，地块、路径、种子与相机仍由程序驱动。材质分区见 [scenery](../../../../assets/presentation/materials/scenery/)。
- 脚本 [art_requirements.py](../../../../tools/art_requirements.py) 仅读取持久要求。[art_theme.py](../../../../tools/art_theme.py) 以当代配置生成可供 Godot 直接加载的主题、样式和用图。118 份派生的 Godot 资源不需要手工逐个改动。素材索引、中文用途和共用定义表由同一个构建入口生成。
- 旧版长剑的两份文件内容相同。正式卡牌和战斗预览现共用 [一份原件](../../../../assets/art/icons/artifacts/jade_sword.png)，对外仍可用 cards/jade_sword.png 覆盖。外置副本在本机项目外另存，仓库只使用一份。

## 用户验收

1. 重新编译客户端后，在 Godot 编辑器打开探索场景。预览网格应正常显示，检查当前输出有无新的 ExplorationMap.RedrawMap 异常。旧输出不会被自动清掉。
2. 进入首页的素材库，分别搜索「紫府入口」「月相」「拼点类型」。核对中文用途、地址和当前生效的来源。月相与拼点类型应命中同一个图集。
3. 进入新游戏，悬停人物并依次点击信息、紫府。两个入口都应有焦点反馈，图案和文字可点。装入主修功法后，空位引导消失。检查拖放、奖励领取和修炼时的显示。
4. 对照模板编辑器、战斗和卡牌详情，确认相同操作状态可辨，卡牌费用、己方敌方、胜负和禁用反馈清楚。切换尺寸和倍率检查长文本与点击区域。
5. 用只读全量盘点核对文件。只有用户明确开始一次换代时才实际移走资源。新一代完成后再按既定要求做全量验收。

6. 打开立体探索，分别看山门、亭子、树冠、地标、草木与石块，切换水墨、描边和镜头距离。场景应保留自然材质及风动。战斗预览核对姿态切换、头像和卡面裁切。
7. 覆盖包按 cards/jade_sword.png 或 art/exploration/character_cell/zifu.png 提供图片，游戏中卡面、人物入口应切换成覆盖包素材。取消覆盖后重新加载，原件应恢复。

8. 资源检查入口 `--check-asset-pipeline` 新增共用卡面、长剑预览、人物入口、按钮状态的核对。见 [AssetPipelineCheck.cs](../../../../scripts/client/ui/AssetPipelineCheck.cs)。本轮未运行。

## 原件归类

| 原路径 | 现路径 |
|---|---|
| `scenes/templates/panel_frame_256.png` | [assets/art/ui/common/page.png](../../../../assets/art/ui/common/page.png) |
| `assets/art/ui/template_editor/panel_frame.png` | [assets/art/ui/common/panel_frame.png](../../../../assets/art/ui/common/panel_frame.png) |
| `assets/art/exploration/character_cell/info.png` | [assets/art/ui/exploration/info.png](../../../../assets/art/ui/exploration/info.png) |
| `assets/art/exploration/character_cell/zifu.png` | [assets/art/ui/exploration/zifu.png](../../../../assets/art/ui/exploration/zifu.png) |
| `assets/art/ui/backpack_base.png` | [assets/art/ui/battle/backpack_base.png](../../../../assets/art/ui/battle/backpack_base.png) |
| `assets/art/ui/character_stats_panel.png` | [assets/art/ui/battle/character_stats_panel.png](../../../../assets/art/ui/battle/character_stats_panel.png) |
| `assets/art/ui/combat_log_panel.png` | [assets/art/ui/battle/combat_log_panel.png](../../../../assets/art/ui/battle/combat_log_panel.png) |
| `assets/art/ui/costs.svg` | [assets/art/ui/icons/costs.svg](../../../../assets/art/ui/icons/costs.svg) |
| `assets/art/ui/indicators.svg` | [assets/art/ui/icons/indicators.svg](../../../../assets/art/ui/icons/indicators.svg) |
| `scenes/battle/observer_paper.tres` | [assets/presentation/materials/arena/paper.tres](../../../../assets/presentation/materials/arena/paper.tres) |

对应的导入记录保留 UID。文件整理后，已有地址在当代绑定表的 addresses 中登记。游戏内素材库按原件用途、名称和生效来源检索。

## 本次涉及的原文件

### 脚本与目录

补充用户入口、功能和当前文件的对应关系。保留原有资源地址和外部覆盖次序。

- 仓库根目录　[README_GODOT.md](../../../../README_GODOT.md)
- assets　[README.md](../../../../assets/README.md)
- assets/presentation　[art_library.json](../../../../assets/presentation/art_library.json)
- scripts/client　[ClientAssets.cs](../../../../scripts/client/ClientAssets.cs)
- scripts/client/artlibrary　[ArtCatalog.cs](../../../../scripts/client/artlibrary/ArtCatalog.cs)
- tools　[build_art_manifest.py](../../../../tools/build_art_manifest.py)

### 主题与控件

共用操作状态、字体和可拉伸底图。布局、真实文本及容器继续保留在场景中。

- assets/presentation　[game.tres](../../../../assets/presentation/themes/game.tres)
- scenes/animation_editor　[animation_editor.tscn](../../../../scenes/animation_editor/animation_editor.tscn)
- scenes/artlibrary　[asset_library.tscn](../../../../scenes/artlibrary/asset_library.tscn)
- scenes/battle　[observer_contest_card.tscn](../../../../scenes/battle/observer_contest_card.tscn)、[battle.tres](../../../../assets/presentation/themes/battle.tres)
- scenes/exploration　[BehaviorCard.tscn](../../../../scenes/exploration/BehaviorCard.tscn)、[CharacterCell.tscn](../../../../scenes/exploration/CharacterCell.tscn)、[CharacterInfo.tscn](../../../../scenes/exploration/CharacterInfo.tscn)、[CharacterMenuButton.tscn](../../../../scenes/exploration/CharacterMenuButton.tscn)、[exploration_view.tscn](../../../../scenes/exploration/exploration_view.tscn)、[exploration_world_3d.tscn](../../../../scenes/exploration/exploration_world_3d.tscn)
- scenes/home　[test_home.tscn](../../../../scenes/home/test_home.tscn)
- scenes/loadout　[player_card_loadout.tscn](../../../../scenes/loadout/player_card_loadout.tscn)
- scenes/practice　[practice_preparation.tscn](../../../../scenes/practice/practice_preparation.tscn)
- scenes/recruitment　[recruitment.tscn](../../../../scenes/recruitment/recruitment.tscn)
- scenes/tca　[tca_editor.tscn](../../../../scenes/tca/tca_editor.tscn)
- scenes/templates　[character_template_editor.tscn](../../../../scenes/templates/character_template_editor.tscn)、[editor.tres](../../../../assets/presentation/themes/editor.tres)、[template_card_library.tscn](../../../../scenes/templates/template_card_library.tscn)、[template_loadout.tscn](../../../../scenes/templates/template_loadout.tscn)
- scenes/ui　[BuffTip.tscn](../../../../scenes/ui/BuffTip.tscn)、[CardTip.tscn](../../../../scenes/ui/CardTip.tscn)、[InfoTip.tscn](../../../../scenes/ui/InfoTip.tscn)

### 探索、菜单与地图

入口图片包含静态装饰，实际命中按透明轮廓计算。地图预览不再访问游戏图层，月相由日历选择。

- scripts/client/exploration　[ExplorationArt.cs](../../../../scripts/client/exploration/ExplorationArt.cs)、[ExplorationMap.cs](../../../../scripts/client/exploration/ExplorationMap.cs)
- scripts/client/ui/exploration　[CharacterMenuButton.cs](../../../../scripts/client/ui/exploration/CharacterMenuButton.cs)、[ExplorationCalendar.cs](../../../../scripts/client/ui/exploration/ExplorationCalendar.cs)

### 战斗、修炼与配装

改用本代界面图片和图集。卡名、占格、充能、判定、动作时序和角色身份由现行数据提供。

- scripts/client/ui　[CardTip.cs](../../../../scripts/client/ui/CardTip.cs)、[ObserverArtCatalog.cs](../../../../scripts/client/ui/ObserverArtCatalog.cs)、[ObserverContestCard.cs](../../../../scripts/client/ui/ObserverContestCard.cs)、[ObserverDuelStage.Cards.cs](../../../../scripts/client/ui/ObserverDuelStage.Cards.cs)、[ObserverDuelStage.Effects.cs](../../../../scripts/client/ui/ObserverDuelStage.Effects.cs)、[ObserverDuelStage.cs](../../../../scripts/client/ui/ObserverDuelStage.cs)、[SharedCardFace.cs](../../../../scripts/client/ui/SharedCardFace.cs)
- scripts/client/ui/loadout　[CultivationRewardMilestones.cs](../../../../scripts/client/ui/loadout/CultivationRewardMilestones.cs)、[CultivationRewardPicker.cs](../../../../scripts/client/ui/loadout/CultivationRewardPicker.cs)、[PlayerLoadoutGrid.cs](../../../../scripts/client/ui/loadout/PlayerLoadoutGrid.cs)、[RewardClaimEffect.cs](../../../../scripts/client/ui/loadout/RewardClaimEffect.cs)
- scripts/client/ui/practice　[PracticePreparation.cs](../../../../scripts/client/ui/practice/PracticePreparation.cs)
- scripts/client/ui/templates　[TemplateBackpackView.cs](../../../../scripts/client/ui/templates/TemplateBackpackView.cs)

### 编辑与选取

共用按钮和提示，更新选中状态与主题的读取方式，支持从中文用途查找已登记素材。

- scripts/client/ui/artlibrary　[ArtLibraryView.cs](../../../../scripts/client/ui/artlibrary/ArtLibraryView.cs)
- scripts/client/ui/recruitment　[Recruitment.Detail.cs](../../../../scripts/client/ui/recruitment/Recruitment.Detail.cs)、[RecruitmentSlot.cs](../../../../scripts/client/ui/recruitment/RecruitmentSlot.cs)
- scripts/client/ui/tca　[TcaEditorView.Budget.cs](../../../../scripts/client/ui/tca/TcaEditorView.Budget.cs)、[TcaEditorView.Samples.cs](../../../../scripts/client/ui/tca/TcaEditorView.Samples.cs)、[TcaEditorView.cs](../../../../scripts/client/ui/tca/TcaEditorView.cs)
- scripts/client/ui/templates　[TemplateCardTile.cs](../../../../scripts/client/ui/templates/TemplateCardTile.cs)、[TemplateEditorSkin.cs](../../../../scripts/client/ui/templates/TemplateEditorSkin.cs)、[TemplateEditorWidgets.cs](../../../../scripts/client/ui/templates/TemplateEditorWidgets.cs)

### 现有检查

保留格位、实际颜色来源及可区分性断言。未执行游戏检查。

- scripts/client/ui　[PlayerLoadoutHostCheck.CharacterRules.cs](../../../../scripts/client/ui/PlayerLoadoutHostCheck.CharacterRules.cs)、[PlayerLoadoutHostCheck.Hex.cs](../../../../scripts/client/ui/PlayerLoadoutHostCheck.Hex.cs)

### 当代配色

只列本次将固定色值改为读取本代配色的原文件。其他人的并行修改不在本条范围内。

- scripts/client/exploration/terrain3d　[ExplorationArchitecture3D.cs](../../../../scripts/client/exploration/terrain3d/ExplorationArchitecture3D.cs)、[ExplorationBotany.cs](../../../../scripts/client/exploration/terrain3d/ExplorationBotany.cs)、[ExplorationInkMode.cs](../../../../scripts/client/exploration/terrain3d/ExplorationInkMode.cs)、[ExplorationScenicBackdrop.cs](../../../../scripts/client/exploration/terrain3d/ExplorationScenicBackdrop.cs)、[ExplorationTerrainMesh.cs](../../../../scripts/client/exploration/terrain3d/ExplorationTerrainMesh.cs)、[ExplorationTerrainProps.cs](../../../../scripts/client/exploration/terrain3d/ExplorationTerrainProps.cs)、[ExplorationTerrainSource.cs](../../../../scripts/client/exploration/terrain3d/ExplorationTerrainSource.cs)、[ExplorationTerrainSurface.cs](../../../../scripts/client/exploration/terrain3d/ExplorationTerrainSurface.cs)
- scripts/client/ui　[BackpackDragPreview.cs](../../../../scripts/client/ui/BackpackDragPreview.cs)、[BackpackScanPreview.cs](../../../../scripts/client/ui/BackpackScanPreview.cs)、[BackpackView.cs](../../../../scripts/client/ui/BackpackView.cs)、[DetailTips.Traits.cs](../../../../scripts/client/ui/DetailTips.Traits.cs)、[InfoTip.cs](../../../../scripts/client/ui/InfoTip.cs)、[ObserverActorPanel.cs](../../../../scripts/client/ui/ObserverActorPanel.cs)、[ObserverBackpackView.cs](../../../../scripts/client/ui/ObserverBackpackView.cs)、[ObserverCardPainter.cs](../../../../scripts/client/ui/ObserverCardPainter.cs)、[ObserverPresentationLayer.cs](../../../../scripts/client/ui/ObserverPresentationLayer.cs)、[ObserverWidgets.cs](../../../../scripts/client/ui/ObserverWidgets.cs)
- scripts/client/ui/animation_editor　[AnimationPreview.cs](../../../../scripts/client/ui/animation_editor/AnimationPreview.cs)、[MotionFinder.cs](../../../../scripts/client/ui/animation_editor/MotionFinder.cs)、[MotionTimeline.cs](../../../../scripts/client/ui/animation_editor/MotionTimeline.cs)
- scripts/client/ui/artlibrary　[ArtImageCanvas.cs](../../../../scripts/client/ui/artlibrary/ArtImageCanvas.cs)
- scripts/client/ui/exploration　[CharacterCell.cs](../../../../scripts/client/ui/exploration/CharacterCell.cs)、[ExplorationWorld3D.cs](../../../../scripts/client/ui/exploration/ExplorationWorld3D.cs)
- scripts/client/ui/loadout　[PlayerLoadoutAttributes.cs](../../../../scripts/client/ui/loadout/PlayerLoadoutAttributes.cs)
- scripts/client/ui/recruitment　[Recruitment.Ledger.cs](../../../../scripts/client/ui/recruitment/Recruitment.Ledger.cs)
- scripts/client/ui/regions　[RegionEditorCanvas.cs](../../../../scripts/client/ui/regions/RegionEditorCanvas.cs)、[RegionEditorView.cs](../../../../scripts/client/ui/regions/RegionEditorView.cs)、[RegionTileCard.cs](../../../../scripts/client/ui/regions/RegionTileCard.cs)
- scripts/client/ui/templates　[CultivationAuthoringFields.cs](../../../../scripts/client/ui/templates/CultivationAuthoringFields.cs)、[TemplateCardLibraryPanel.cs](../../../../scripts/client/ui/templates/TemplateCardLibraryPanel.cs)、[TemplateSpinePreview.cs](../../../../scripts/client/ui/templates/TemplateSpinePreview.cs)

### 本轮补充文件

以下补列上文尚未出现的文件。场景只保留结构、引用、操作和实际文案。客户端脚本读取共享配色与字号，绑定动作及图片，保留真实数值和回调。预览和验收脚本同步使用新的资源类型。

- scenes　[map_editor.tscn](../../../../scenes/map_editor.tscn)
- scenes/battle　[battle_observer.tscn](../../../../scenes/battle/battle_observer.tscn)、[observer_actor.tscn](../../../../scenes/battle/observer_actor.tscn)、[observer_actor_jade.tscn](../../../../scenes/battle/observer_actor_jade.tscn)、[observer_actor_vermilion.tscn](../../../../scenes/battle/observer_actor_vermilion.tscn)、[observer_arena.tscn](../../../../scenes/battle/observer_arena.tscn)、[observer_backpack.tscn](../../../../scenes/battle/observer_backpack.tscn)、[observer_combat_log.tscn](../../../../scenes/battle/observer_combat_log.tscn)、[observer_combat_log_history.tscn](../../../../scenes/battle/observer_combat_log_history.tscn)、[observer_pending_slot.tscn](../../../../scenes/battle/observer_pending_slot.tscn)、[observer_stats.tscn](../../../../scenes/battle/observer_stats.tscn)
- scenes/exploration　[Character.tscn](../../../../scenes/exploration/Character.tscn)、[CharacterMenu.tscn](../../../../scenes/exploration/CharacterMenu.tscn)
- scenes/loadout　[cultivation_reward_picker.tscn](../../../../scenes/loadout/cultivation_reward_picker.tscn)
- scenes/templates　[template_library.tscn](../../../../scenes/templates/template_library.tscn)
- scenes/tests　[battle_assets_preview.tscn](../../../../scenes/tests/battle_assets_preview.tscn)、[unified_card_preview.tscn](../../../../scenes/tests/unified_card_preview.tscn)
- scenes/ui　[Backpack.tscn](../../../../scenes/ui/Backpack.tscn)
- scripts/client/exploration　[ExplorationSession.cs](../../../../scripts/client/exploration/ExplorationSession.cs)、[TerrainArt.cs](../../../../scripts/client/exploration/TerrainArt.cs)
- scripts/client/ui　[BackpackHexGrid.cs](../../../../scripts/client/ui/BackpackHexGrid.cs)、[ObserverDuelActor.cs](../../../../scripts/client/ui/ObserverDuelActor.cs)、[ObserverPreviewSkin.cs](../../../../scripts/client/ui/ObserverPreviewSkin.cs)、[ObserverVerificationDriver.cs](../../../../scripts/client/ui/ObserverVerificationDriver.cs)、[UiFill.cs](../../../../scripts/client/ui/UiFill.cs)、[UnifiedCardPreview.cs](../../../../scripts/client/ui/UnifiedCardPreview.cs)
- scripts/client/ui/exploration　[BehaviorCardView.cs](../../../../scripts/client/ui/exploration/BehaviorCardView.cs)、[Character.cs](../../../../scripts/client/ui/exploration/Character.cs)、[ExplorationHud.cs](../../../../scripts/client/ui/exploration/ExplorationHud.cs)、[ExplorationView.cs](../../../../scripts/client/ui/exploration/ExplorationView.cs)
- scripts/client/ui/landmarks　[LandmarkEditorView.cs](../../../../scripts/client/ui/landmarks/LandmarkEditorView.cs)
- scripts/client/ui/recruitment　[Recruitment.cs](../../../../scripts/client/ui/recruitment/Recruitment.cs)
- scripts/client/ui/tca　[TcaEditorView.TemplatePicker.cs](../../../../scripts/client/ui/tca/TcaEditorView.TemplatePicker.cs)、[TcaEditorView.Variants.cs](../../../../scripts/client/ui/tca/TcaEditorView.Variants.cs)
