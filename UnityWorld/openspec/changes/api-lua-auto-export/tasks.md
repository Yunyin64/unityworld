## 1. 核心生成逻辑

- [ ] 1.1 在 APIMgr.cs 中新增 `ExportLua()` 方法：遍历 `_apis`，按 APIType 分组，为每组调用 `GenerateLuaFile()`
- [ ] 1.2 实现 `GenerateLuaFile(APIType, List<API>)`：按设计模板拼接 Lua 字符串，写入 `Data/LuaScripts/{APIType}.lua`
- [ ] 1.3 实现类型转换逻辑：Int/Float → `tonumber(x)`，其他 → 直接传
- [ ] 1.4 实现可选参数守卫：`?` 前缀参数生成 `if x ~= nil then ... end`
- [x] 1.5 按签名识别 `Result` 输出，其他参数依声明顺序传入。用返回布尔的 Condition、返回角色列表的 Scope 和无返回的普通 Action 验收。[TCA 导出回归](../archive/2026-12-08-add-tca-effect-composition/tasks.md)

## 2. 集成调用

- [ ] 2.1 在 `APIMgr.Init()` 末尾调用 `ExportLua()`
- [ ] 2.2 更新 `Data/LuaScripts/Init.lua` 的 require 列表，加入 `require("Contest")`（如有新文件）

## 3. 验证

- [ ] 3.1 在临时目录重新导出并核对现有动作、条件和拼点的 Lua 调用。发布整个 Action 模块前，分别验证 `Deploy` 与 `Recall` 的缺省实参和成功返回值。随包包装从上下文读取 `Deployed`、`Recalled`，当前签名未声明这些返回值，重新导出会遗漏它们。
- [ ] 3.2 确认现有卡牌脚本（card_xxx.lua）调用不报错
- [x] 3.3 验证 `Init.lua` 加载生成的 `CombatCard_Scope.lua`，用两个实参调用 `SelectNpcs(ctx, "Self")` 可取得本卡主人。
