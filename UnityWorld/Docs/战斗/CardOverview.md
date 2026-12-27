# 卡牌速览

## 已选基础卡

[第 1 至 44 轮](已选基础卡.md)合计 153 项。平行系列按五行逐张配置，十种双色射击中的雷击和陨石术沿用前轮同一张。查卡名后，以定义的 ID 在 [Lua 目录](../../Data/Card/Lua) 读取对应脚本。

| 类型 | 数量 | 定义与说明 |
|---|---:|---|
| 法术 | 59 | [法术表](../../Data/Card/BasicSpells.json)含双色射击、五行状态与位置相关法术。冰锥术保留刺击 |
| 功法 | 40 | [新增 34 门](../../Data/Card/BasicGongFa.json)，另有[玄锐诀、玄生诀、临阵磨枪、后继有人](../../Data/Card/GongFaBase.json)及[聚元诀和吐纳诀](../../Data/Card/GongFaBaseLing.json)。修炼记录分在[通用表](../../Data/Practice/GongFa/BasicGongFa.json)和[五行表](../../Data/Practice/GongFa) |
| 物品 | 46 | [卡牌表](../../Data/Card/BasicItems.json)与[物品表](../../Data/Item/BasicItems.json)同 ID，含 5 种符箓、6 种基础丹药和 15 种读取时生效的属性光环 |
| 法宝 | 8 | [效果表](../../Data/Card/BasicArtifacts.json)中 xx 代表器型，法宝激活期间响应胜负 |

[符箓的开场与召回](TCA与关键词拓展/符箓.md) · [属性光环的叠加与撤销](TCA与关键词拓展/五行亲和光环.md)

### 配装与修炼样本

| 样本 | 功法 ID | 当前功法 |
|---|---|---|
| 金系装配样本 | `Ling_XuanRui` | 玄锐诀，逐行，入门后获得锐意术和金亲和 |
| 木系装配样本 | `Ling_XuanSheng` | 玄生诀 |
| 水系灵修 | `Ling_XuanHai` | 玄海诀 |
| 火系灵修 | `Ling_XuanYan` | 玄炎诀 |
| 土系灵修 | `Ling_XuanDe` | 玄德诀 |
| 测试武修 | `wu_stone_body` | 原位改为临阵磨枪，公开坐标 (4,1) 为装备格 |
| 本命物装配样本 | `hun_frost_mind` | 原位改为后继有人 |
| 陆青岚、沈归云、顾长风 | `Ling_ZeYuan`、`Ling_GuiYuan`、`Ling_YuQi` | 聚元诀、吐纳诀、御风诀，依次保留逐行、扩圈、逐列。三人原来没有脚本的烈焰斩换成一格一火的灼烧术 |

五本玄字诀的[六个奖励节点](../角色/战外修炼.md#五本玄字诀的奖励)共用一套结构。其余功法各自配置节点。下表按五行列出修炼定义，各招费用看卡面。

| 修炼表 | 原占位名称 | 当前功法 |
|---|---|---|
| [金](../../Data/Practice/GongFa/LingJin.json) | 锋锐诀、金罡诀、金元诀、金煞诀 | 乘锋诀、乘隙诀、黄雀在后、煞锐诀 |
| [木](../../Data/Practice/GongFa/LingMu.json) | 生发诀、青木诀、木元诀、木灵诀 | 煞生诀、乘春诀、乘风诀、玄生诀 |
| [水](../../Data/Practice/GongFa/LingShui.json) | 流变诀、水御诀、水元诀、水灵诀 | 煞海诀、乘寒诀、吐纳诀、玄海诀 |
| [火](../../Data/Practice/GongFa/LingHuo.json) | 炎攻诀、火御诀、火元诀、火煞诀 | 煞炎诀、乘雷诀、聚元诀、玄炎诀 |
| [土](../../Data/Practice/GongFa/LingTu.json) | 厚重诀、地载诀、土元诀、土灵诀 | 煞德诀、乘罡诀、乘势诀、玄德诀 |

其余功法见[通用修炼表](../../Data/Practice/GongFa/BasicGongFa.json)。道途、扫法和奖励组合供首轮实战评估。

## 历史卡表

以下为早期速览。部分旧描述仍标有 CD，当前实际费用、占格和效果以正式数据与战斗脚本为准。

## CardBaseHuo

- **射击**｜火系射击，造成5点火射伤害｜Size1 CD6 FaShu｜灵耗:Huo1
- **回灵**｜立刻抽取3点MP转化为灵元｜Size1 CD5 FaShu｜灵耗:Huo1
- **爆燃**｜全卡加速1s｜Size2 CD10 FaShu｜灵耗:Huo2
- **火枪**｜火系刺击，造成8点火刺伤害｜Size2 CD15 FaShu｜灵耗:Huo1
- **自燃**｜给自己加1层燃烧，抽取1灵元｜Size2 CD2 FaShu｜灵耗:无
- **烈焰斩**｜4点火斩，击中本体则施加1燃烧｜Size1 CD5 FaShu｜灵耗:Huo1
- **焚烧**｜转化1点木灵元回蓝1｜Size1 CD4 FaShu｜灵耗:无

## CardBaseJin

- **斩击**｜金系斩击，造成2点金斩伤害｜Size1 CD2 FaShu｜灵耗:Jin1
- **加速**｜充能上方卡牌，使其CD减少1 tick｜Size1 CD5 FaShu｜灵耗:无
- **重斩**｜金系重斩，造成6点金斩伤害｜Size2 CD4 FaShu｜灵耗:Jin1
- **回旋斩**｜3点物理斩击，每触发一次攻击卡为自己充能1s｜Size2 CD8 FaShu｜灵耗:无
- **破甲**｜消除对方5点护盾值｜Size2 CD5 FaShu｜灵耗:无
- **金甲**｜展开12点金系护盾｜Size1 CD8 FaShu｜灵耗:Jin2
- **金针**｜1点金刺，击中本体则下次manaCost减1｜Size1 CD2 FaShu｜灵耗:Jin1

## CardBaseMu

- **刺击**｜木系刺击，造成4点木刺伤害｜Size1 CD4 FaShu｜灵耗:Mu1
- **转化**｜将至多1个任意灵元转化回蓝条MP｜Size1 CD12 FaShu｜灵耗:无
- **木灵**｜加速上方一张卡（CD累计速率提升100%），可叠加｜Size1 CD5 FaShu｜灵耗:Mu1

## CardBaseShui

- **回复**｜回复2点HP｜Size1 CD3 FaShu｜灵耗:Shui1
- **水盾**｜展开水系6点护盾｜Size1 CD5 FaShu｜灵耗:Shui1
- **冻结**｜冻结敌方随机一张正在CD中的卡牌，暂停其CD 1 tick｜Size2 CD3 FaShu｜灵耗:Shui1

## CardBaseTu

- **打击**｜土系打击，造成3点土打伤害｜Size1 CD3 FaShu｜灵耗:Tu1
- **格挡**｜土系格挡4点｜Size1 CD3 FaShu｜灵耗:无
- **土缚**｜减速敌方随机一张卡（CD累计速率降低50%），可叠加｜Size1 CD5 FaShu｜灵耗:Tu1
