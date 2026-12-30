# Godot 探索、模板编辑与战斗观察客户端

项目文档统一放在 [UnityWorld/Docs](UnityWorld/Docs/File.md)，历史素材台账位于其中的 `art` 目录。

## 美术管理与整代重建

首页打开「素材库」，可以按名称、中文用途和地址搜索。搜索「紫府入口」「月相」「拼点类型」查看当前生效的来源和共用关系。

| 目的 | 入口 |
|---|---|
| 查需要表达的功能和交互 | [跨代制作要求](tools/art/requirements.json)和[玩法定义清单](tools/art/definitions.json) |
| 改控件、配色和场景用图 | [公共主题](assets/presentation/ui_theme.json)、[配色](assets/presentation/ui_colors.json)、[场景与图集](assets/presentation/ui_visuals.json) |
| 查本代文件、场景和程序绘制理由 | [当前绑定](tools/art/current.json) |
| 检查漏登、引用、切片和新增自绘 | `python -X utf8 tools/art.py audit --report` |
| 给下一位制作者交接 | `python -X utf8 tools/art.py brief --report` |
| 预览清空范围、备份恢复和重建 | [美术操作说明](tools/art/README.md) |

更新绑定或设计配置后用 `python -X utf8 tools/build_art_manifest.py` 生成主题、九宫格、场景用图和资源索引。只改现有地址下的图片时沿用原有功能要求。清空后的中间版本允许加载失败，实际重建完成后再做全量验收。

## 测试首页与可视布局

用 Godot .NET 打开仓库根的 `project.godot`，按 **F5** 进入测试首页。点「战斗测试」可以在当前窗口开始默认实战，点「返回来源页」回到首页。要自选双方，请进「角色模板编辑器」。地图返回会结束本次行程，模板有未保存修改时可以保存、放弃或取消。

首页右上角的 **修行百科** 可以直接打开。按 **Ctrl + F** 在当前目录内搜词名、别名或正文，用空格组合多个词。点正文链接或页底关联词继续读，用 **Alt + ← / →** 后退和前进，按 **Esc** 返回首页。收藏和最近阅读的 20 条保存在本机 `user://encyclopedia.cfg`，与游戏存档分开。

词条按[词库](assets/encyclopedia/entries.json)中的卷和条目顺序显示。`Name` 同时用于关联、收藏和阅读记录，改名时同步核对 `Related` 与[扫法示例](assets/encyclopedia/scan_examples.json)的 `Terms`。图标填[界面资源表](assets/presentation/ui_visuals.json)里已有的用途名。规则说明和示例由客户端维护，玩法变化后需要同步核对。首页不为查词创建世界。

主游戏窗口、独立试战窗口和重开后的观察器默认以 **1920×1080** 打开。首页的「界面缩放」可选 75%、100%、125%、150%；各工具也可用 **Ctrl + 加号**（或等号）、**Ctrl + 减号**调整，**Ctrl + 0** 恢复 100%。设置自动保存，新开的窗口沿用该倍率。

改窗口分辨率只改变可用空间。比如 100% 时，240 像素宽的控件从 1920×1080 换到 1280×720 后仍宽 240 像素；手动调到 125% 后才宽 300 像素。角落控件按各自窗口边缘定位。窄窗口可滚动查看放不下的内容，地图自己的加减号仍控制地图视野。

在 2D 编辑器中打开对应的场景即可直接检查和调整布局。保存后按 **F6** 调试当前页。

用 F5 调试时，如果浮窗四周出现黑边，在浮窗右上角的 **⋮ → 嵌入式窗口尺寸** 里选择 **伸展以适应**。Godot 将这个选项保存在当前电脑的项目编辑器设置里。右上角显示实际游戏分辨率，拖动浮窗后会跟着变。

| 场景 | 可以直接调整的区域 |
| --- | --- |
| [修行百科](scenes/encyclopedia/encyclopedia.tscn) · [词条正文](scenes/encyclopedia/entry_page.tscn) · [扫法图解](scenes/encyclopedia/scan_guide.tscn) | 分类与检索、规则和实例、逐批查看格序。调试从首页右上角进入。 |
| [人物格](scenes/exploration/CharacterCell.tscn) · [修士](scenes/exploration/Character.tscn) · [人物菜单](scenes/exploration/CharacterMenu.tscn) | 近景构图、人物位置、圆形功能入口 |
| [人物信息](scenes/exploration/CharacterInfo.tscn) · [紫府](scenes/loadout/player_card_loadout.tscn) | 人物属性、持卡栏、背包装配和功法奖励 |
| [3D 世界探索](scenes/exploration/exploration_world_3d.tscn) | 立体地图、环境光、镜头、地点详情和行程操作 |
| [2D 地图测试](scenes/exploration/exploration_view.tscn) | 地图、人物名牌、日期、地点详情、缩放和行程操作 |
| [角色模板编辑器](scenes/templates/character_template_editor.tscn) | 模板库、背包装配、卡库、详情和试战按钮 |
| [地标编辑器](scenes/landmarks/landmark_editor.tscn) | 从测试首页打开，编辑地标定义、预览 PNG 并导出到世界地图 |
| [战斗观察器](scenes/battle/battle_observer.tscn) | 两侧储物阵、人物、Buff、待发飞牌、播放控制和战报 |
| [卡牌详情](scenes/ui/CardTip.tscn) · [Buff 详情](scenes/ui/BuffTip.tscn) | 供各窗口悬浮层实例化的图片、标题、文本和宽度 |

角色模板编辑器的主场景负责摆放各区域。修改区域内部布局时，直接打开 [模板库](scenes/templates/template_library.tscn)、[背包装配区](scenes/templates/template_loadout.tscn) 或 [卡库](scenes/templates/template_card_library.tscn)。例如，卡库的搜索框和关键词列表都在卡库子场景里。

**场景拆分检查豁免**　以后盘点客户端 `.tscn` 的大小、行数或节点数时，跳过 [战斗素材预览](scenes/tests/battle_assets_preview.tscn)。它用于查看原始素材，观察器仍通过固定节点路径读取其中的皮肤资源。

动态栏位在编辑器中显示容量样文，如「这里显示七个字」。正式内容由 C# 绑定。移动背包请选中背包面板或它的子场景，卡面绘制、拖放和悬浮会使用它的新位置。卡牌和 Buff 的排版分别在各自的提示场景中调整。

## 开始新游戏与首次装配

用 Godot .NET 按 **F5**，在首页点 **开始新游戏**。新局直接进入修士脚下的地块。人物在左下方高亮，起手持有「修炼」「探索」「闭关疗伤」。草原有专属近景，其他地形缺少近景时使用对应地形图和地名。

1. 鼠标移到修士身上，再移到右侧的「信息」。查看练气期、农户之子、勤勉、地灵根。机缘应为 11，五行亲和各 100。关闭信息窗，回到原人物格。
2. 点「紫府」。丹田为空，功法栏只有一本《五行轮转功》。将书拖到人物上身或丹田松开，功法应吸附到中央，展开 5×5 格。拖到人物图外或取消拖动，丹田应保持空置。
3. 点击功法进度条下方发光的 **0**。法术栏应自动显示并突出「万用转化」。同一册重复点击不会再发牌，从功法详情提前领取也共用这次记录。
4. 把法术拖到中央的主功法上，界面应提示重叠。再拖到空格，界面应显示「未保存」。整个过程教程和大世界都没有走时间，当前暂定功法进度为 0/600。

| 如何退出 | 再次进入紫府时应看到的结果 |
|---|---|
| 首次装配不点保存，点「×」关闭 | 丹田为空，书和法术都在。重装书后，0 点节点已领，法术栏定位到原来那张牌 |
| 装好书和法术，点「保存」再关闭 | 书在中央，法术在保存的格子里。两张牌各一张 |
| 返回首页，重新开始新游戏 | 新修士只有一本未装配的书，0 点奖励重新待领 |

在人物格向下滚动可退回地图。单击邻格查看详情，再把地图放大到 200% 并继续向上滚动，近景仍应属于修士本人所在格。切换视角不会改变日期或配装。

## 天下舆图

从正式新局或读档后的个人界面点右上角 **天下**。当前版本允许从开局查看全境，供体验组织调度。查图不会授予地权、触发建宗或推进任何周历。个人地图仍按本人的视野和相邻地格判断移动。

- **找人**　从「势力」搜索「太行剑派」。地图会框住在场成员，右侧显示全体名册。点成员看本人，再点所在地点看同格人物和地标。菱形旗记跟随在场成员，不表示山门或领土。点「上页」可沿原路返回。
- **看地**　拖动地图，滚轮缩放，双击近观。按 F 看全境，Ctrl + F 搜当前名录。切到「山川」可按地标名或标签查找，例如「灵矿」。从「地貌」切到「金元气」，色阶按当前主位面的浓度排名，指向或选中地格可查实际有效值。
- **安排行程**　选门人和目的地，点「规划路线」看步行格数。点「查看首步」进入该成员的个人地图，再点选中的邻格才会启程。查图会暂停自动行走，返回后可手动继续。规划只供本次会话参考，实际行程以已经提交的移动为准。
- **切换培养**　点「返回培养」回到原修士，或从「门下」点选另一人进入其培养。按 Esc 逐层返回。天下页点「存档」后从首页读回，应直接进入天下，原有培养轮次和进度仍在。个人页保存则回到对应成员。镜头、筛选条件和规划线不写入世界档。

场景入口见[天下舆图](scenes/sect/sect_world.tscn)，视角切换见[探索会话接入](scripts/client/ui/exploration/ExplorationView.Sect.cs)。

## 保存游戏与继续游戏

**想反复打狼，就在点「探索」前留档。** 紫府的「保存」只确认配装。关闭紫府，回到人物格或地图，点右上角「保存游戏」。选「新建存档」，填入「打狼前」，点「保存」。看到「已保存」后即可退出。

在首页点 **继续游戏**，存档按最近保存的时间排在前面。选中「打狼前」再点「进入游戏」，也可以双击或按回车。点「返回」或按 Esc 回首页。打开列表时不会创建世界。

要清理存档，选中后点「删除存档」，核对名称与保存时间，再点「确认删除」。删除无法撤销。读取失败时可以留在列表里换一份档。

读档不要求版本号一致。普通新增字段沿用代码中的初始值，原有整数可以读成浮点数或文本。读取不会改写原档。缺少必要的持卡关系、编号失效或数值无法安全转换时会提示失败。

- 读档或保存成功后，再次保存会选中这份档。点「确认覆盖」才会替换它。想保留原档就选「新建存档」并换名。战斗结束、返回首页、退出和另开新局都不会自动写档。
- 没有存档时点「继续游戏」会显示「暂无存档」。写入失败可改名重试或取消，原档保留。文件位于 `user://Saves/<存档名>.save.json`，Windows 默认目录是 `%APPDATA%\Godot\app_userdata\修仙slg\Saves`。
- 人物窗口、故事待答、整备、修炼准备、战斗或修炼回放、疗伤演出期间不能保存。回到主界面后需重新点「保存游戏」。地图测试、收徒、三维预览和独立试战没有正式写档入口。
- 在两周之间打开保存窗口会暂停自动行走。关闭窗口后，原来的自动行程仍有效才会继续。读回在途档时停在已提交的进度，可点「继续」走一周或选「自动」。例如存下 50/100，重开后应仍在出发格，目标和进度不变。

### 三份独立手动档的验收预期

从新局按上节装书、领「万用转化」并确认摆位。每行都选「新建存档」，使用互不重名的验收档。存好后完全退出并重启，从首页选对应档读取。下表假定期间没有额外行动，周数为本轮培养累计用时，大世界日期应始终不变。

| 手动档 | 操作 | 读回后应看到 |
|---|---|---|
| 验收－探索前 | 在人物格留档。随后探索、迎战并打完狼妖，**不再保存**就退出 | 培养 0 周，探索 0 次。原书和法术各一张，位置相同，0 点奖励不能再领。再探索仍是狼妖，战果允许变化 |
| 验收－战后 | 从探索前的档再打一次，记下实际伤势和掉落。回到地图，单击别格查看详情，再另存 | 培养 4 周，探索 1 次。修士仍在原格，伤势和物品与存前一致，不重放战斗。再探索应出现「灵修招生简章」。检查后重新读战后档再做下一行 |
| 验收－疗伤后 | 选有单格常驻伤势的战后档，点「闭关疗伤」，记下消散的伤势，等演出结束再另存 | 培养 8 周，探索和疗伤各 1 次。被治好的那张伤势已移除，其余伤势、功法进度和物品与存前一致 |

当局没有可治伤势时，疗伤应只提示原因。可另从探索前的档打出有伤势的战果。调试时用 `TrainMgr.Instance.GetByNpcId(actor.Id).ElapsedWeeks` 和 `BehaviorMgr.Instance.GetCards(actor.Id)` 中各卡的 `UsageCount` 核对周数和次数。现有[教程战斗检查](scripts/client/ui/PlayerLoadoutHostCheck.TutorialCombat.cs)可对照操作和结算时机，跨进程存读需按上表另行验收。

## 第 4 步　从空丹田到满级抽选

在 **1920×1080** 下从「开始新游戏」另开一局。以下为手动验收步骤。数值均为暂定，按实际跨过的节点操作，不限定闭关次数。首次目标为首个非零门槛的 1.2 倍，不能把固定所得 240 点作为判断成功的条件。

每一步记录本册进度、境界修为、基础补灵、持有卡和已领项。地图看当前培养日期，调试时对照 `TrainMgr.Instance.GetByNpcId(actor.Id).ElapsedWeeks` 与 `WorldTime.CurrentDate.ElapsedWeeks`。移动、探索和收功只增加前一个值。

| 玩家操作 | 预期变化 |
|---|---|
| 先点「修炼」，返回，再进入「整备」 | 可以空丹田查看准备页，尚不能正式开始。整备、返回都不扣周 |
| 装《五行轮转功》，点击 0 点，拖入万用转化，保存并关闭紫府 | 持有区多一张法术。准备页显示保存的构筑，功法 0/600、修为 0/1000，尚未耗周 |
| 开始闭关，暂停、倍速或跳过，查看收功 | 一次完整闭关暂定经过 24 教程周。核对基础、运转、功法实增、修为实增与新伤。进度超出容量时按两处上限分别截断 |
| 跨过 200 后先看属性，再到紫府手领 | 未领期间没有额外属性。领取后基础抽灵修正生效，不多发卡。重复点、放弃摆位都不再变化 |
| 再次运转，在 400 点位置点一次 | 下一场带入新属性。400 点只有一个入口，持有区同时增加灵气射击和灵盾术，各一张 |
| 练满 600，打开抽选、退出、重开并点末张 | 默认悟性 10 且池子充足时看到三张，重开内容顺序相同，只获得点中的一张。继续练满级书不会凭空增加境界修为 |
| 在地图切手动，确认一个可走邻格 | 每实际前进一步增加一周教程时间，满级书进度与修为不变。仅查看地图、重新打开界面不走时间 |

**换书补查**　《五行轮转功》练满后，按下节的探索流程从招生简章收下五本功法。在紫府装上玄锐诀并保存。清掉不合新布局的摆位，再确认移动一周。悟性 10 且修为有空间时，玄锐诀与修为各增 5，轮转功仍为 600，抽灵奖励和境界保留。重新开始游戏不继承已收功法和旧局耗时。

## 从遭遇狼妖到强盗求饶

用 **1920×1080** 从首页点「开始新游戏」。确认实际渲染分辨率。首位修士的个人劫缘池起初只有一次狼妖事件，故事与选项走[正式定义和脚本](UnityWorld/Docs/叙事/叙事_执行与行为卡.txt)。

1. 确认探索卡显示「4 周」。空丹田点「探索」，培养日期增加 4 周，原地出现「遭遇狼妖」和唯一的「迎战」按钮。此时没有战前准备或战斗舞台。停留、滚轮、拖动和 Esc 不移动地图、不重复扣周。
2. 点「迎战」，左边是我方，右边是灰狼。对照姓名、形象、境界或类型、主功法、扫描方式、格盘、战前资源和特性。悬停卡牌查看详情。点「整备」装书。未保存就关闭紫府仍为空丹田，再进紫府保存后己方刷新，对手保持原样。也可在另一局先练到攻防节点、领牌后再探索。主功法和境界均有余量、每周 5 点时，各增加 20 点。
3. 点「开战」。两块原格盘向两侧滑开，出现「战斗开始！」后才开始扫描。可以暂停、切换速度、展开战报。第一击尚未命中时，战报也不提前公布伤害。等最后一人退场后，查看胜负字幕、双方姓名、新伤和掉落。悬停伤势或物品查看详情。胜利会获得提示中的一件材料，败退或平局没有掉落。
4. 在战果页点「战报」查看完整记录，收起后点「重放」。重新观看时，格盘、人物和战报都从开场开始。点「跳过」仍停在相同的战果页。点「返回」才回到原人物格或地图，人物旁只显示一次短记录。再开一局，从地图走一遍「探索 → 迎战 → 整备 → 开战」，暂停后跳过，重放再返回。核对地图位置、培养周数、功法进度、物品和常驻伤势。临时对手在首帧前已注销，重放不再扣周、结算或抽奖。
5. 打开「信息」查看年龄、余寿和每周伤损。练气修士点「闭关疗伤」，一格伤耗 4 周，两格重伤耗 12 周。两种伤都有时先选疗程，同档随机治一张。疗程内每周照常练功，健康扣 1 点再加全部在身伤势的格数。最后一周结束，抽中的伤势卡在原位消散，待腾位的伤势在盘边消散。人物旁提示实际卡名和耗周，例如「流血已被治疗，耗时 4 周」。无伤时只提示原因。
6. 也可跳过疗伤直接点「探索」。狼妖战无论胜、负、平，正常开局第二次探索都应经过 4 个培养周，显示「灵修招生简章」。点「收下功法」后打开紫府，核对《玄锐诀》《玄生诀》《玄海诀》《玄炎诀》《玄德诀》各一本、进度均为零，原主功法与摆放不变。
7. 有「火生土」时，可换《玄炎诀》为主功法并带上它闭关。每次成功使用「火生土」，功法上应显示「修为+1」（倍率前暂定值）。「木生火」和使用火灵元支付的「灵气射击」均不触发这笔收益。
8. 收书后可先整备、保存游戏。再次点「探索」，经过 4 周遇到「拦路强盗」。点「迎战」，对手应持长剑，主功法为《临阵磨枪》。战后重放或跳过都不重复耗周或发奖。
9. 胜利后点「返回」，应出现「强盗求饶」。长剑随剧情交付，收书后核对《临阵磨枪》《碎玉强斩诀》《碎玉强刺诀》《平分秋色》各一本，进度为零。原构筑不变。在紫府换上《临阵磨枪》，让长剑覆盖装备格，留足 SP 和空格，应带出斩、刺、格。保存再打开，三招各一张。败退、平局没有求饶或赠礼。本轮再点「探索」应提示池空，日期不变。

专项入口供按需验收。后端使用 `--story-option-tests`、`--npc-movement-tests` 和 `--template-tests`。客户端从首页传 `--check-tutorial-combat` 走正常收场和近景疗伤，另一次加 `--skip-replay` 走地图跳过和待腾位疗伤。两条路径都从空丹田开始，检查整备、过场、战报、连续重放、跳过和返回。加 `--combat-speed=0.5`、`1`、`2` 或 `3` 选择倍率，地图分支可加 `--skip-at=hit`、`entry` 或 `defeat` 分别在命中前、入包中或退场时跳过。无头检查只覆盖视口和交互。实窗采样可传 `--player-loadout-captures=<绝对目录>`。录制机无法驱动原生鼠标时，可加 `--combat-capture` 用紫府的放置操作装书并正常保存，此模式不验拖放。

## 3D 世界探索

从首页打开「3D 世界探索」，也可以在编辑器里打开 [三维探索场景](scenes/exploration/exploration_world_3d.tscn) 后按 F6。左键选择地块，合法邻格可以再点一次或点「启程」。右键拖动旋转，中键拖动平移，滚轮缩放。真实世界使用当前探索视野、日期及逐周行程。

「地形样板」打开一张 357 格的海陆组合，可切换格线，点选任一格查看邻近地形。「山门近景」切到同一张地图上的透视镜头，可看暖色侧光、栖霞山门的岩石台基和瓦坡，以及山谷里的体积雾。「返回全景」恢复正交地图。样板期间真实行程暂停。

### 相邻地形怎么接

| 位置 | 建模规则 | 样板例子 |
| --- | --- | --- |
| 格心 | 地形标签、海拔和水文控制起伏、底色与植被密度 | 平原保留开阔地，雪山形成显著主峰 |
| 两格之间 | 共享格边顶点并向两侧格心插值。邻山抬高接缝，水岸按地面与水面交线裁剪 | 两山之间保留山脊。滨海平地压低成浅滩，邻海的陡坡保留岩面 |
| 三格共角 | 三个格心共同计算顶点和法线 | 山地、林地、海岸交会时，坡面与水线在同一处收口 |
| 林缘与河道 | 植被密度随邻域渐变，河道沿核心记录的相连水文边成形 | 树木从密林渐稀，河道跨格后接到河口 |

逻辑格继续用现有轴坐标与距离。三维画面按六边形生成三角网格，绘制时合批，选格时从镜头对实际陆地与水面三角形求交。最外圈使用一圈邻格来算接缝。移动后，重叠的地块可从相同位置重新生成相同网格。

《文明 VII》环境美术提到他们参考了微缩场景，并在高处读图和近处分辨材质之间取舍。参考图里的跨格山脊与自然海岸可以用共享边、角及岸线裁剪实现，公开教程也给出了这类连接的构造。当前实现来源于这些通用做法和项目的实际地图结构。 [Firaxis 环境美术访谈](https://www.hookedgamers.com/features/2024/10/23/the_art_of_civilization_vii_-_an_interview.html) · [六边形坡面与三格共角](https://catlikecoding.com/unity/tutorials/hex-map/part-3/) · [海岸网格和浪花](https://catlikecoding.com/unity/tutorials/hex-map/part-8/)

岩壁用三平面投影和物理材质贴图，针叶与阔叶沿立体枝条分布。Forward+ 用于水面屏幕空间反射、接触阴影和近景体积雾。样板里的建筑体量、山道、远山背景和灯光为本项目制作。贴图的原始资产和处理方式见 [3D 探索素材来源](assets/art/exploration/terrain3d/SOURCES.md)。 [Godot 的屏幕空间效果](https://docs.godotengine.org/en/stable/tutorials/3d/environment_and_post_processing.html) · [Godot 的体积雾着色器](https://docs.godotengine.org/en/stable/tutorials/shaders/shader_reference/fog_shader.html)

### 描边

右上角「描边」控制效果。独立视口用同一套作画相机和网格输出山体、树冠、建筑等类别，屏幕合成结合主视口深度识别遮挡轮廓，用法线识别表面折线。因此可单独为檐口和台阶保留短线，也可把相互叠住的树叶收成较轻的树冠轮廓。远山的笔触随距离淡出。 [屏幕空间几何边缘](https://developer.nvidia.com/gpugems/gpugems2/part-ii-shading-lighting-and-shadows/chapter-15-blueprint-rendering-and-sketchy) · [Epic 的对象遮罩](https://dev.epicgames.com/documentation/unreal-engine/post-process-materials-in-unreal-engine?lang=en-US)

「MapCamera / OutlinePass」的 ShaderMaterial 里可分别调山体、建筑和植被的目标线宽。900 像素画高下默认是 3.35、1.85、0.78 像素。轮廓粗细随类别、美术设置与画面尺度变化，内部折线使用单独的强度。分类缓冲会复用叶片的透明裁切和风动，关闭描边也会停止绘制分类缓冲。 [《罪恶装备 Xrd》美术技术分享](https://media.gdcvault.com/gdc2015/presentations/Motomura_Junya_GuiltyGearXrd.pdf) · [稀疏线条如何传达形体](https://gfx.cs.princeton.edu/pubs/DeCarlo_2003_SCF/)

### Tile 覆盖

开发种子 12345 的真实位面生成了目录里的 26 种 Tile。已逐项检查它们能转换为显示参数，并验证同坐标换类型、改海拔和邻格变成水域会使新快照触发重建。真实探索在读取结算快照后更新地形。

地形样板使用了其中 10 种定义。真实地图按标签、颜色、海拔、温度和水文组合模型。绝界长城还使用通用地表，竹海与雨林仍共用通用树型，河道侧翼按中心线生成窄水道。26 种 Tile 的独立造型及完整水文范围需要单独验收。

## 2D 探索试玩

在测试首页选择「地标编辑器」。可以新建草稿，也可以在地标库选择现有定义并复制。填写一个新 ID，导入 PNG，点击「导出新地标」。编辑器把定义写入地图数据目录的 `Data/LandMarkDefines`，新导入的图写入 `src/landmarks`。返回首页后重新进入「2D 地图测试」，有图的地标会在地图格与地点缩略图里显示。想在指定格查看，可填一行 `列,行` 固定坐标，由编辑器校验默认地图能否生成。

用 Godot .NET 打开项目，选中 [exploration_view.tscn](scenes/exploration/exploration_view.tscn) 后按 **F6**。命令行也可从仓库根目录启动：

```powershell
dotnet build Xianxia.Client.csproj
godot --path . res://scenes/exploration/exploration_view.tscn -- --exploration
```

先点格子预览地形和路程，再点同一个合法邻格确认启程。启程立即经过一周。默认使用**自动**模式，此后每隔片刻继续已确认的这段路，每次只走一周。抵达、遇阻、结算失败或进度不再增加时停止。抵达后等你选择下一格。

右下角放缩放和自动／手动切换。手动模式会多出「继续」，途中点一次才再过一周。两种模式都允许途中切换；点地图只查看地点，当前行程的目的地仍由出发时的选择决定。滚轮也可缩放，中键可拖图。改变窗口宽高后，日期仍在顶部中央，人物和地点面板贴左，操作组贴右下。[探索素材清单](UnityWorld/Docs/art/exploration_asset_manifest.md)

例如，默认速度每周 50，相邻距离 100。确认首周后是新月，人物留在原格，进度 50/100。自动模式稍后走完第二周并停下；若在首周切到手动，则等你按「继续」才到达。第二周是上弦，人物从原格走到目标格，镜头随行。

## 模板编辑与战斗观察

在测试首页选择「角色模板编辑器」。左侧区分只读的“项目模板”和可编辑的“我的模板”，复制后可调整属性、摆放已有 Card、保存个人草稿并进入原战斗观察界面试战。

编辑器快速使用、个人库位置、六项人工检查及当前验证边界见 [模板编辑器快速开始](UnityWorld/Docs/template-editor/QUICKSTART.md)。卡牌 Keyword 筛选由实际目录生成，多选为“同时满足”；缺图卡牌显示名称，仍可编辑。编辑器只加载定义，试战启动独立游戏窗口；关闭试战后可继续编辑，未保存内容不会被试战隐式保存。

在玩家背包、模板装配和形状库里，按住左键拖动本体，点一次右键就绕卡牌中心顺时针转 60°。模板的 `InitCardPlacements[].Rotation` 保存 `None`、`Clockwise60`、`Clockwise120`、`Clockwise180`、`Clockwise240` 或 `Clockwise300`。公开位置记录局部 (0,0) 在盘面上的中心，左上格为 (1,1)。中心可以为空，命中只看本体。新卡按原始 `SizeShape` 起手，转向只跟随本次装配。

**制卡和 TCA**　卡形库只选 `Card`，勾选 GongFa 后，一级和额外等级从 `Backpack` 选择背包。扫法随功法保存。数字表示实际批次，青色是固定本体，金色是装备格。编辑形状时，先看共用功法和等级再原地保存。只改一门就换新 ID 另存，随后单独保存这门功法。TCA 辅助填写只能引用已有形状，草稿、样本和正式采用分开提交。

**转向与回放验收**　把以左端为中心的双格卡放到公开 (3,3)，抓住右端 (4,3)，保持光标不动右击。左端仍在 (3,3)，右端转到 (3,4)。转满六次复原，非法松手或取消保留原布局。试战中让空心卡引灵后移动或离场，缩放并重播。灵元应飞向事件发生时的中心，只点亮该卡真实占格。出牌从当时中心起飞，入包按新中心落位。

玩家在功法背包里把整张卡摆在真实背包之外，并让至少一个实际占格与有效格沿六向之一共边，即可将它设为备战卡。备战卡可旋转，彼此不能重叠。本命物扩出来的有效格也可以用来贴边。位置和朝向保存在配装中，进战时候补只带卡牌实例。

操作和格序见[六边格配装](UnityWorld/Docs/战斗/背包战斗现行设计.md#配装操作与扫描预览)。用 `godot --path . --windowed --borderless --resolution 1920x1080 -- --check-hex-backpack` 运行专项窗口检查，加 `--player-loadout-captures=<目录>` 保存实窗截图。此入口独立于首页演示角色。

**2026-12-21 配装窗口检查**

| 入口 | 实际结果 |
| --- | --- |
| `--check-hex-backpack` | Windows 图形窗口 1920×1080、1440×900 均通过。验证六边两侧命中、斜向空角、错行扩展后的观战悬停、六转、60° 与 300° 同名牌、取消、斜边备战、关窗后新建窗口恢复、模板导入导出与试战。两档各留 7 张截图 |
| 详情和批次 | 择元经逐行、御气诀逐列、归元诀扩圈。副功法不改当前扫法。详情区分圆心、进度和下一奖励，悬停显示真实末格和同批争用 |
| 装备与扩展 | 在模板检查的独立数据副本里新建两门测试功法。长剑盖住装备格后预览三招，保存后登记。横两格功法随背包原点对齐，切到直扫后不显示扩圈标记。向上扩包三行后共有 31 个有效格，拆掉备战卡唯一支撑会拒绝保存，重开还原 |
| `--check-card-tip-loadout`、`--check-player-loadout-host` | 两项均停在首页演示角色持卡检查。日志记录 `jin_fa`、`mu_fa` 缺少功法定义。专项检查未改这两项的前置条件，不能据此判定首页流程通过 |

本机验证记录在 `.local-verification/hex-backpack-ui-20261221/`。宽窗和窄窗的日志、截图分别以 `wide` 和 `narrow` 命名。首页两个检查的输出为 `card-tip.stdout`、`host.stdout`。

首页「战斗测试」、编辑器顶部「战斗观察」和底部「进入试战」共用 `res://scenes/battle/battle_observer.tscn`。三处均从 Tick 0 暂停，点「播放」即可观看扫光、灵元飞入、卡牌点亮、交手特写与音效，也能调速、单步、查战报和重开。静态素材预览仍可单独 F6 运行 `res://scenes/tests/battle_assets_preview.tscn`。

首页、编辑器顶部和直接启动观察器默认读取 [row-ring](assets/testing/battle_cases.json)。陆青岚用择元经逐行，沈归云用归元诀扩圈。世界和战斗种子均为 48031，每批 10 Tick，上限 5000 Tick。选择 `--observer-case-id=row-column` 可对阵逐列的顾长风。三人的[项目模板](UnityWorld/Data/Npc/BackpackTrial.json)也可在编辑器选择或复制。

编辑器底部「进入试战」使用当前配装、所选对手、外观和「参数」中的实际值，启动独立窗口并保留草稿。重开沿用该次输入。旧案例 `console-basic-template` 仍保留，其引用的功法定义尚不完整。

### 人物外观

模板编辑器的人像右侧可以选部位、换款式、染色、恢复原色，也可以随机组装和预览动作。项目模板可直接预览动作，点「复制后换装」建立个人草稿。人物骨架随模板性别切换。外观写进标准的 `NpcDefine.Appearance`，发起试战时冻结双方装配结果，重开时读取同一份输入。

默认男角采用墨髻、玉剑和灰蓝披肩，女角采用绛带高马尾、朱衣和木符。默认部件曾从两张备招原画拆出，目前每个部位使用独立 PNG。男女骨架和独立部件目录位于 [Spine 人物资源](assets/art/battle/spine/)。战斗舞台继续决定进退、镜头、命中停顿和特效时点，Spine 4.2 时间线据此驱动人物姿态。两套骨架共用皮肤部件，新款式可用相同插槽名和独立部件 ID 加入目录。非人形模板沿用原展示。

男女试战骨架使用同一套人形命名。可导出带独立 PNG 的 Spine 4.2 导入副本，作为动作和换装的起点。骨骼名、前后层级与复制步骤见 [试战人形骨架制作说明](tools/spine/README.md)。

## 运行与操作

Windows 发布使用 Godot .NET 的匹配导出模板。执行 `tools/Export-Windows.ps1 -Godot <Godot 控制台程序> -OutputDirectory <发布目录>`，脚本会把外部 `Data`、`src` 随 `Xianxia.exe` 一起交付。通过 `-- --check-asset-pipeline` 可以在项目和发布程序里检查卡图共享、跨场景卡面复用和回收上限。

### 2D Mod 素材

用 `--asset-mod=example=<包根目录>` 启用测试包，可按顺序传入多个包。包根下的 `src` 放原始图片，`Data/Appearance` 放外观组件声明，`script` 留给脚本扩展。若包内有 `src/cards/Ling_XuanRui.png`，会按资源挂载顺序替换同地址卡图。

一份最小的前发声明可以保存在 `Data/Appearance/front.json`。图片位于同一包的 `src/hair/example.png`，尺寸与坐标使用骨架局部单位。后发需要自己的声明和地址。

```json
{
  "Slot": "hairFront",
  "Address": "hair/front/example",
  "Label": "示例前发",
  "Rigs": {
    "male": [{ "Image": "hair/example.png", "X": 0, "Y": 0, "Width": 48, "Height": 40 }]
  }
}
```

在标准 NPC JSON 中可写 `"Appearance": { "HairFront": "hair/front/example[#555555]" }`。只指定前发时，后发在装配时从后发候选独立选取。省略 `[#555555]` 或写成 `[]` 会使用原图颜色。一个插槽需要随动作换图时，在同一组件里为每张图声明对应的 `Key`，例如眼睛的 `base` 和出招时的 `angry`。

在仓库根目录执行：

```powershell
dotnet build Xianxia.Client.csproj
# 将 godot 替换为本机 Godot .NET 可执行文件路径。
godot --path . res://scenes/templates/character_template_editor.tscn -- --template-editor
# 直接运行原战斗观察器：
godot --path . res://scenes/battle/battle_observer.tscn -- --battle-observer
```

- 开场流程结束后停在 **Tick 0，已暂停**。观察模式不推进背景世界。
- **播放**默认每秒推进 10 个完整战斗 Tick。双方按自己的主功法逐行向下、逐列向右或从功法本体扩圈。
- **交手特写**随倍率切换。×½ 和 ×1 时，玩家参与的对拼和直击都给特写。×2 和 ×3 时，只有对拼给特写，直击留在原画面，背包继续扫。触发特写的 Tick 完整结算后，整场战斗等镜头回场才走下一步，期间不补跑。中途调速从下一次交手起改变镜头类型。
- **暂停**：立即停止逻辑时钟，已提交的短动画收尾后静止；继续播放不补跑暂停期间的时间。
- **单步 +1** 在暂停时推进一个完整 Tick。充能可让同一角色在这一步内扫过多批，甚至跨轮。
- **重开当前案例**：在独立观察器里重启该战斗窗口，在当前窗口里只更换后台模拟进程，保留完整案例、双种子、参与者顺序、步数配置及数据/核心版本。数据版本变化会停止重放并显示诊断；不会换回另一套默认数据。
- 悬停卡片查看实例 ID、真实占格、点亮需求、冻结及累计使用/生效次数。两张同定义射击共用图片，但状态独立。

属性区显示气血 当前/上限、灵力 当前/上限、SP 占用/角色上限，以及护盾当前值。上限通过核心只读投影取得，不修改原属性缓存；SP 上限不是背包格数。不可用上限显示 ? 并提供诊断。HP 归零后加伤口并恢复 HP 是核心行为，失败以核心结果为准。

核心按 Tick 提交终态快照和有序表现事实，客户端据此播放灵元飞入、点亮、新卡入包、待发飞牌和头顶结算。待发卡从储物阵的实际占格飞到人物身后，拼点时沿角色外侧展开。伤害来自实际扣血记录。正常结束会播完末步表现，再停留供查看或重开。

## 会话日志

战斗、观察器与闭关共用 v3 表现帧。旧帧缺少事件前后值，版本不符时请用当前程序重新录制。

每个游戏进程使用独立的 `user://Logs/observer/<UTC时间>-<进程ID>/` 目录，保存 `input.json`、`core.log`、`records.jsonl`、`presentation-v3.jsonl`。旧版表现帧需要用当前程序重新录制。错误时另写 `failure.txt`。实际路径出现在控制台 `[BattleObserver] ready ... logs=...` 和底部状态提示中；当前 Windows 项目位于 `%APPDATA%\Godot\app_userdata\修仙slg\Logs\observer\`。

底部卷轴显示最近两条完整行摘要，悬停可看原文；点击“展开”可滚动查看全部原始战报，点击“收起”返回战斗。完整记录仍在会话文件中。重开采用新进程，是为了隔离核心静态 ID 和监听状态；不反射清理核心私有状态。

## 核心独立与共享验证

- `UnityWorld/UnityWorld.csproj` 输出纯 .NET 8 `UnityWorld.dll`，不引用 Godot。核心提供观察记录与无副作用属性投影，直接消费模板进行装配；模板配置检查和 HP/MP/SP 预览由客户端 `scripts/client/templates/TemplateEditorValidator.cs` 提供，正式 JSON/Lua 仍由项目内容提供。
- `Xianxia.Client.csproj` 通过 ProjectReference 引用核心，客户端代码位于 `scripts/client/`。
- `scripts/client/battle/` 为纯 C# 观察会话/值快照；`assets/testing/battle_cases.json` 保存共享案例输入。Godot 和 `tools/client-observer/` 编译同一份适配代码，不复制 NPC 数值或卡位。
- 原 `UnityWorld/Console/UnityWorld.Console.csproj` 保留原测试入口作为兼容基线，没有改成读取新案例清单。
- Godot 编辑器直接加载 `UnityWorld/Data`；原控制台加载构建输出目录 Data。验证比较实际 JSON/Lua 文件集与 SHA-256，不只比较模板 ID 和种子。

以下命令分别创建全新的验证进程，并比较完整输入、Tick 0 到结束的状态与原始 Trace：

```powershell
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj
dotnet run --project tools/client-observer/ClientObserver.csproj -- --root=. --output=.local-verification/battle-observer/check-a.jsonl --no-event-observer
dotnet run --project tools/client-observer/ClientObserver.csproj -- --root=. --output=.local-verification/battle-observer/check-b.jsonl --observe-repeat=25 --mode=play
dotnet run --project tools/client-observer/ClientObserver.csproj -- compare .local-verification/battle-observer/check-a.jsonl .local-verification/battle-observer/check-b.jsonl
```

输出配套 `.case.json` 保存完整输入，`.identity.json` 保存源文件指纹，`.records.jsonl` 保存观察记录。Compare 要求双方都有 `.case.json`，差异会输出第一处字段路径；成功示例为 `OBSERVER_MATCH frames=741`。指定 `--case-input=<某次.jsonl.case.json>` 可在新进程重放保存的完整案例；只检查前几步时可加 `--stop-tick=20`。

保留的核心加载烟测：

```powershell
dotnet run --project UnityWorld/Console/UnityWorld.Console.csproj -- --core-smoke-test
godot --headless --path . -- --core-smoke-test
```

两个宿主加载真实世界并推进 3 Tick，成功输出 `CORE_SMOKE_OK seed=12345 ticks=3 tiles=40000`。烟测模式优先于观察模式，测试结束会退出。

## Godot 自动验证入口

有画面的验证会保存初始/扫描/伤口候选时点/结果截图及逐 Tick JSONL：

```powershell
$verifyDir = Join-Path (Get-Location) '.local-verification/battle-observer/godot-check'
godot --path . res://scenes/battle/battle_observer.tscn -- --battle-observer "--observer-verify=$verifyDir" --observer-mode=step
```

`--observer-mode=auto` 使用实际播放时钟；`--observer-restarts=3` 在完成后连续启动三个新观察器进程并携带当前输入。每次运行写 `godot-<模式>-<编号>.jsonl` 和同名 `.jsonl.case.json`，可与共享 CLI 基线严格比较。窗口尺寸可用 Godot 的 `--resolution 1600x900` 参数；默认窗口为 1920×1080。

自动操作通过 viewport 注入鼠标移动、按下和释放，经过 Godot GUI 命中检测，覆盖实际按钮回调和坐标路径；它不是操作系统鼠标控制，也不是人工验收。自动播放验证另保存连续 18 个显示帧、光线位置样本及暂停稳定检查，用于检查插值而不是只看逻辑 Tick 截图。各次验证是否通过以输出证据为准，不以入口存在、编译或启动成功代替验收。

## 素材与目录

| 路径 | 内容 |
| --- | --- |
| `src/cards/` | 外置正式卡图目录，含 10 张独立卡图 |
| `assets/art/ui/` | 公共原件和探索、战斗、紫府、修炼等界面用图 |
| `assets/presentation/actors/` | 每名战斗示例角色的动作库，各姿态仍可分别替换 |
| `assets/presentation/materials/` | 战场、探索、收徒、动作预览与三维地表材质 |
| `assets/art/icons/mana/` | 金、木、水、火、土 5 张灵元图标 |
| `assets/art/icons/artifacts/jade_sword.png` | 长剑卡与静态素材预览复用同一张原件，包内地址为 `cards/jade_sword.png` |
| `assets/presentation/card_visuals.json` | Card 定义 ID → 图片/裁切/朝向；状态仍按实例 ID 管理 |
| `assets/presentation/mana_visuals.json` | 既有元素 ID → 图标；激活亮度由客户端绘制 |
| `UnityWorld/Docs/art/card_asset_manifest.json` | 历史批次的卡牌和五行原稿记录。现行范围以玩法定义清单和盘点结果为准 |
| `UnityWorld/Docs/art/battle_asset_gaps.md` | 其余卡图、UI、动作帧和特效缺口；后续批次待确认 |
| `UnityWorld/Docs/art/battle_observer_integration.md` | 字段白名单、事件缺口、案例覆盖及详细基线 |
| `UnityWorld/Docs/art/observer-evidence/` | 本次结构化验证摘要、源码边界与复核记录 |
| `.local-verification/battle-observer/` | 本机完整运行日志、逐 Tick 大文件和画面证据 |

已登记共用卡面的牌按名称、费用、实际占格和招式类型显示。专用图或未知映射缺失时记录来源并保留名称回退。通用费用与五行费用使用同一组图集。

## 当前验证与保留事项

2026-10-27 原控制台默认案例实际完成：TeamB（苏灵儿）胜，`AllDefeated`，740 Tick。源/输出 Data 各 166 文件且完全相同；原控制台 565 条战斗 Trace 与共享适配器逐条相同。共享适配器的两次新进程、每 Tick 25 次读取、自动多 Tick 推进及完整输入重放均获得 741 帧一致结果。

本轮原有回归合计 487 条断言通过；Godot 烟测通过。最终自动播放、单步及三次重开均与基线完整输入和 741 帧一致；另用不同双种子、案例 ID 和 30 Tick 上限验证重开没有回退默认输入。连续 18 个显示帧证实同 Tick 内插值与双方独立扫描，暂停后保持稳定；1440×810 和 1600×900 均完成画面检查。443 个受保护文件哈希无变化。

最终摘要见 `UnityWorld/Docs/art/observer-evidence/godot-data-comparisons.json` 和 `visual-verification.json`，画面在同目录的 `screenshots/`。11 种卡和 5 种灵元均通过加载与静态素材图集验收；重伤在默认战斗中未产生，按明确标注的两格素材预览核验，没有改核心数据强行制造战斗画面。

原有 C# 告警、NuGet/NCalcSync 告警、重复 Trigger ID、缺 ExtraElementDefines/Item 及两张主功法 Lua 的“未 return table”提示均保留，详见接入说明。`UnityWorld/.gdignore` 阻止后端被 Godot 导入，后端不需要 `.uid`。正式导出包的数据和 NLua 原生依赖打包尚不在本次验证范围。

旧素材预览曾于 2026-10-14 完成 Godot .NET 运行和 10 张原素材加载验证，截图保留在 `UnityWorld/Docs/art/battle_assets_preview.png`，来源见 `asset_manifest.json`、`generation_prompts.md`。旧预览的 5×6 示例布局、数值和日志不是本观察器的战斗数据。

## 战斗素材预览与观察器

静态素材预览和正式观察器共用战斗主题、背包、属性框、战报及头像裁切。预览页保留原来的节点路径和静态示例，正式场景从本代资源区引用外观。

两侧背包、中央人物、上方待发与底部信息沿用旧构图，真实数据仍是当前五乘五布局。顶部提供播放/暂停/单步/当前案例重开。小格保留名称、分段底色点亮与冻结/使用反馈，悬停查看完整实例信息；属性框显示当前值/真实上限。

新画面见 `UnityWorld/Docs/art/observer-evidence/screenshots-preview-skin/`；本轮对照结果见 `preview-skin-verification.json`。

## 2026-10-31 战斗表现扩展

实现说明及当前验证证据见 `tools/client-observer/PRESENTATION.md`；核心事件、纯属性读取、UI 组件分别见同目录 `CORE_PRESENTATION.md`、`STAT_PROJECTION.md`、`UI_PRESENTATION.md`。上文 2026-10-27 数量与文件哈希是历史首版证据。

新增验证入口：

```powershell
dotnet run --project tools/client-observer/ClientObserver.csproj -- --root=. --check-presentation-core
dotnet run --project tools/client-observer/ClientObserver.csproj -- --root=. --verify-stat-projection
dotnet run --project tools/client-observer/ClientObserver.csproj -- --root=. --check-presentation-player
```

`--observer-no-animations` 仅用于明确要求跳过演出的检查。它会一并跳过灵元飞入和交手特写。`--observer-presentation-fixture=<绝对目录>` 使用构造的视觉案例，用来单独检查特定表现。

用户实测修正：扫描光线独立跟随最新逻辑进度；跨 Tick 的无关动画并行，生效名称与伤害淡出不阻塞新事件。同一多格卡的底色与图片合并连续绘制，长剑不再被内部格线切断。
