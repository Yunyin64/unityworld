# 通用功法展示台

在仓库根目录运行下面的命令，再打开 [本地展示台](http://127.0.0.1:8090/)。

```powershell
python -m http.server 8090 --bind 127.0.0.1 --directory tools/cultivation-workbench
```

「本次展示」横排对照当轮功法。点功法、节点或卡牌查看详情，可复制整组或单条 Markdown 到聊天。「选择功法」只调整当轮展示，所选条目随当前页面地址保留。桌面宽度下，2、3、4 本各排一行，6 本排 2×3，8 本排 2×4。

## 更新下一轮

内容来自同目录的 `data.json`，修改后刷新页面。

- `showcase.title` 和 `showcase.methodIds` 指定首页标题与展示顺序。打开首页基础地址即可看默认组合。
- `groups` 定义目录分组。`byElement: true` 按五行展开，普通分组可容纳没有五行归属的功法。
- `methods` 保存功法及节点。空模板保留分组、侧重和空节点数组。节点数量按具体功法安排。
- `cards` 每个 ID 只保留一条卡牌定义。固定节点通过 `cardId` 引用。抽取节点用 `tags`、`draw`、`pick` 描述规则，可以用 `poolElement` 限定五行。候选卡须有 `inDraftPool: true` 并同时匹配所列标签。

## 首批草案来源

金系 8 张固定卡与 16 个抽取节点来自《魂修构筑想法》的最后一版金系提案。金行疾运沿用同一讨论里较早的卡面，作为共享候选单独入库。固定卡的候选池资格及卡牌 Tag 是本展示台为核对匹配关系设置的试配字段。木、水、火、土各保留四个空位。 [金系提案](chatgpt-conversation://6b17f856-82a4-83ea-b3f8-da0b7b66fc95)

结构与术语参考项目现行资料。 [功法系统](https://drive.google.com/file/d/1bUKI6Zb4wECnhE1U4Dlof23EwBLxgFai/view) · [练气灵修功法与战斗卡设计总结](https://drive.google.com/open?id=1TrcUruFrrsSGfPXyFveB49j7sYopE3fG) · [现有 TCA](https://drive.google.com/open?id=1gScRbLRCdNW71yqVuLz1LG-ak1os1M6e) · [玩法与接口索引](https://drive.google.com/open?id=1UgqDHYeTK35inmYOdNaax1ROw1Ia8VIh) · [数值设计原则](https://drive.google.com/open?id=11uynn-0sV2ltMx1Yek3UDGH90LaIcHFo)
