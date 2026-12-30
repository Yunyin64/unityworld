# 建筑背包与联合运转实现任务

按 [技术设计](design.md) 先抽取共用布局，再接入建筑装配，最后拼接两份独立快照。新增类型和成员为建议名。验收局面见 [能力规格](specs/stage-backpack-composition/spec.md)，示例地标、卡牌和形状由测试独立准备。

## 1. 从修士装配中抽取通用布局

- [ ] 1.1 新增 `BackpackData.cs`，将 `NpcBackpackData.cs` 的尺寸、格子表、原包基准、中心和摆放表移入通用数据。让 `NpcBackpackData.Layout` 持有独立实例，外层保留 `Path` 与 `PendingWounds`。在 `BackpackModelTests.cs` 对照两个布局和一次深复制，修改任意一份的格子、旋转及占格列表，验证另外两份各自独立。
- [ ] 1.2 将现有 `NpcBackpackEntry` 的通用摆放内容提取为共用条目。将 `NpcSystemBackpack.CellsFromPosition`、`SetPosition` 和 `NpcBackpackValidation` 中的纯空间判断归到共用布局逻辑，复用 `BackpackCoordinates`。用相同轮廓、卡形、中心与朝向验证两侧占格相同，越界或重叠时均保留原布局。
- [ ] 1.3 调整修士装配、选主功法、装配预览和快照中直接受字段变化影响的读写。沿用 `NpcCardData.MainGongFaCardId` 与 `MainGongFaLevel` 的选择来源，向内层提供已解析的主卡身份与扫法。核对切换主功法后布局和扫法同步更新，道途、装备、本命物、待装配伤口仍由修士侧处理。
- [ ] 1.4 在 `SaveJson.cs` 和 `SaveMgr.Actors.cs` 的 `RestorePlacements` 对齐现有 NPC 装配的嵌套读写与派生占格恢复。更新直接受影响的 `WorldSaveTests.Actors.cs` 夹具，核对同版保存再读取后主功法、道途、中心、旋转和实际占格一致。

## 2. 在世界中建立地标持有的建筑背包

- [ ] 2.1 在建筑装配流程中根据当前主卡解析背包形状和扫法，生成与修士侧同类型的 `BackpackData`。复用 `ShapeType.Backpack`、`BackpackScanMode` 和主卡本体的 `SizeShape`。在 `BackpackModelTests.cs` 中用两张普通测试卡分别关联两种布局，验证只依赖主卡及对应的布局信息就能建盘。
- [ ] 2.2 在 `Object/LandMark` 新增 `LandMarkBackpackData` 和 `LandMarkSystemBackpack`，每份 `LandMarkBackpackData.Layout` 独立持有一个 `BackpackData`，由 `LandMarkMgr` 按地标实例 Id 管理外层数据的接入、查询和清理。用两座同定义的地标分别装不同附件，核对主卡、附件和局部摆位独立，移除一个地标后另一座仍能读取。
- [ ] 2.3 更换建筑主卡时通过共用布局逻辑重算局部轮廓、原点、扫法和摆放，校验通过后再一起提交。在 `BackpackModelTests.cs` 用 16 格背包、4 格主卡和 2 格附件核对剩余 10 格。在原地标换上提供 19 格扩圈布局的主卡，核对布局与扫法都随主卡更新，仍能放下的附件沿用原摆法。

## 3. 让修士使用地标上的现成装配

- [ ] 3.1 在 `Stage/StageBackpack/StageBackpackComposition.cs` 定义本场拼接输入，接收地标实例、两包相对位置与朝向、主导侧。沿 `InitializeStage → InitParticipants → CreateFromValidatedNpc → FromNpc` 传递。在测试专用的 `Stage` 子类里验证两名修士先后接入同一地标，各场只有本人，读取同一套建筑装配。
- [ ] 3.2 从 `NpcBackpackData.Layout` 和 `LandMarkBackpackData.Layout` 各取一份深复制的布局快照。卡牌数据在修士侧沿用 `GetStageCardSnapshot`，建筑侧复制地标装配中的主卡和附件。在 `InitDeck` 前合并局内上场列表。用修士未持有的响应类附件核对其局内卡只创建一次、能读取对应数据、只响应一次。退出后核对修士持卡和地标装配。
- [ ] 3.3 让 `StageBackpack` 按两份 `BackpackData` 快照建盘，`StageNpc` 保留外层 `NpcBackpackData` 查询入口并共用本场合盘结果。复用 `BackpackCoordinates.Rotate`、`GetCells` 和 `Neighbor`，处理六向共边、完整占格、整体平移。用一条斜边接通、相隔一格拒绝和向上拼接核对 `MainOrigin`、两个中心及原有卡位。拼接失败以及局内位移后，两侧世界装配都保留原有卡位。
- [ ] 3.4 在 `StageBackpackData.cs` 增加 `GetCellSource` 和卡入场来源记录。按主体类型与实例 Id 区分修士和地标。把修士的卡推过接缝后，核对 `GetCardCells` 查到的每个落点都属于建筑，卡的入场来源仍为修士。
- [ ] 3.5 在 `StageNpcSettlement.cs` 和 `StageSettlement.cs` 按入场来源汇总消耗，建筑侧变化按地标提供给玩法。用修士和建筑各自的消耗卡同时扣份的场面，核对个人清单只含本人卡，建筑消耗只计一次，独立运转不改写世界。
- [ ] 3.6 沿用 `StageNpcRoundFunc.cs` 和 `StageNpcManaFunc.cs` 的轮首供灵。在 `BackpackTimingTests.cs` 覆盖建筑主导、计划 3、初始 MP 5、空格足够的场面，核对开场一次补 3 枚、余 2 MP，局部区域扫完不触发新轮。

## 4. 由本场主导方排一次全盘格序

- [ ] 4.1 在 `StageBackpackScan.cs` 将 `BuildScanBatches` 的内部排格依据拆为扫法、投影后的主导中心和主导卡本体格。普通入口和拼接入口共用排格逻辑。用同一布局分别核对主功法和建筑主卡各自主导时的扩圈首批、逐行与逐列格序，每轮每格仅出现一次。
- [ ] 4.2 在 `BackpackTimingTests.cs` 核对切换主导后 `MainCardId`、`IsMainCard` 和结算里的 `MainGongFaCardId` 仍指向原功法。使用 3 批和 5 批的独立布局对照常速 10 Tick 一批时的换轮点，分别为第 30 和第 50 Tick。
- [ ] 4.3 在 `Stage/README.md` 补充两侧 System、外层 Data 与内层 `BackpackData` 的组合关系、联合入场示意和六格位移例子。对照实际入场签名、扩圈首批以及轮首调用点，确保玩法能据此接入已有地标装配并选择主导背包。

## 5. 用同一张卡贯通入场、位移和扫描

- [ ] 5.1 在 `TcaAlignmentTests.Spatial.cs` 覆盖接缝两侧的方向查询与 `TrySlide`。按「功、推、甲｜空、主、乙」验证卡甲跨界后实例、持有者、蓄灵保留，原格腾空，建筑侧落点可查，只有一次成功位移。把附件摆在第一步时验证原位不动且无成功事件。
- [ ] 5.2 在 `BackpackTimingTests.cs` 从联合入场推进同一排六格。核对修士扩圈时第 2 批移动甲、第 4 批到达新末格，建筑扩圈时第 4 批移动甲、已扫落点不补发。检查两场各自只推进一份轮次，结束局内运转后两份世界装配均可复用。
