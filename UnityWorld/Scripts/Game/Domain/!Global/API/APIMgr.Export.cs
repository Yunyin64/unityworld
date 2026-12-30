using System.IO;
using System.Reflection;
using System.Text;
using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>导出 API 参考文档和 Lua 包装文件。</summary>
    public partial class APIMgr
    {
        // ── 输出文档 ──────────────────────────────────────────────

        /// <summary>
        /// 将当前已加载的 TriggerDefine、API Condition、API Action 输出为 Markdown 参考文档。
        /// </summary>
        /// <param name="outputDir">输出目录路径，默认为 tag-design-assist/docs 目录</param>
        public void ExportDoc(string outputDir = null)
        {
            outputDir ??= Path.Combine(AppContext.BaseDirectory, "Docs");
            var sb = new StringBuilder();
            sb.AppendLine("# API 参考");
            sb.AppendLine();
            sb.AppendLine($"> 自动生成时间，共 {_apis.Count} 个API，{TriggerDefs?.GetAll().Count() ?? 0} 个Trigger");
            sb.AppendLine();

            // ── Trigger 部分 ──
            sb.AppendLine("## Trigger（配置条目）");
            sb.AppendLine();
            sb.AppendLine("触发定义见 `Data/Trigger/` 下按事件分类的 JSON。");
            sb.AppendLine();
            sb.AppendLine("| ID | 描述 | Score | Weight | Tags | ConflictTags |");
            sb.AppendLine("|---|---|---|---|---|---|");

            if (TriggerDefs != null)
            {
                foreach (var t in TriggerDefs.GetAll())
                {
                    string tags = t.Tags.Count > 0 ? string.Join(", ", t.Tags) : "-";
                    string conflicts = t.ConflictTags.Count > 0 ? string.Join(", ", t.ConflictTags) : "-";
                    sb.AppendLine($"| {t.ID} | {t.Desc} | {t.Tca.Score} | {t.Tca.Weight} | {tags} | {conflicts} |");
                }
            }

            sb.AppendLine();

            // ── Condition 部分 ──
            sb.AppendLine("## Condition（条件函数）");
            sb.AppendLine();
            sb.AppendLine("| 函数名 | 描述 | 参数 |");
            sb.AppendLine("|---|---|---|");

            foreach (var api in _apis.Values)
            {
                var attr = api.Method?.GetCustomAttribute<APIFuncAttribute>();
                if (attr == null || attr.ApiType != APIType.Condition) continue;

                string paramStr = FormatParams(api.ParamsList);
                sb.AppendLine($"| {api.FuncName} | {api.Desc} | {paramStr} |");
            }

            sb.AppendLine();

            // ── Action 部分 ──
            sb.AppendLine("## Action（动作函数）");
            sb.AppendLine();
            sb.AppendLine("| 函数名 | 描述 | 参数 |");
            sb.AppendLine("|---|---|---|");

            foreach (var api in _apis.Values)
            {
                var attr = api.Method?.GetCustomAttribute<APIFuncAttribute>();
                if (attr == null || attr.ApiType != APIType.Action) continue;

                string paramStr = FormatParams(api.ParamsList);
                sb.AppendLine($"| {api.FuncName} | {api.Desc} | {paramStr} |");
            }

            sb.AppendLine();

            // ── 其他（未分类） ──
            var otherApis = _apis.Values.Where(a =>
            {
                var at = a.Method?.GetCustomAttribute<APIFuncAttribute>();
                return at == null || (at.ApiType != APIType.Condition && at.ApiType != APIType.Action);
            }).ToList();

            if (otherApis.Count > 0)
            {
                sb.AppendLine("## Other（其他/未分类）");
                sb.AppendLine();
                sb.AppendLine("| 函数名 | 描述 | 参数 |");
                sb.AppendLine("|---|---|---|");

                foreach (var api in otherApis)
                {
                    string paramStr = FormatParams(api.ParamsList);
                    sb.AppendLine($"| {api.FuncName} | {api.Desc} | {paramStr} |");
                }

                sb.AppendLine();
            }

            // ── 写入文件 ──
            if (!Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            string filePath = Path.Combine(outputDir, "API参考.md");
            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
            LogMgr.Instance.Dbg("[APIMgr] ExportDoc 完成，已输出到: {0}", filePath);
        }

        /// <summary>
        /// 格式化参数列表为可读字符串
        /// </summary>
        private static string FormatParams(List<Param> paramsList)
        {
            if (paramsList.Count == 0) return "-";
            return string.Join(", ", paramsList.Select(p =>
            {
                string opt = p.IsOptional ? "?" : "";
                return $"{opt}{p.Name}:{p.Type}";
            }));
        }

        // ── 导出 Lua 包装函数 ──────────────────────────────────────

        /// <summary>
        /// 按 APIType 分组，自动生成 Lua 包装函数文件到 Data/LuaScripts/
        /// </summary>
        public void ExportLua(string outputDir = null)
        {
            outputDir ??= Path.Combine(AppContext.BaseDirectory, "Data", "LuaScripts");
            if (!Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            var groups = new Dictionary<(Scope, APIType), List<API>>();

            foreach (var api in _apis.Values)
            {
                var attr = api.Method?.GetCustomAttribute<APIFuncAttribute>();
                if (attr == null || attr.ApiType == APIType.None || attr.ApiType == APIType.Scale)
                    continue;

                var key = (attr.Scope, attr.ApiType);
                if (!groups.ContainsKey(key))
                    groups[key] = new List<API>();
                groups[key].Add(api);
            }

            foreach (var kv in groups)
            {
                GenerateLuaFile(outputDir, kv.Key.Item2, kv.Key.Item1, kv.Value);
            }

            LogMgr.Instance.Dbg("[APIMgr] ExportLua 完成，已生成 {0} 个文件到: {1}", groups.Count, outputDir);
        }

        /// <summary>生成指定分类和作用域的 Lua 文件</summary>
        private void GenerateLuaFile(string dir, APIType apiType,Scope scope, List<API> apis)
        {
            var sb = new StringBuilder();
            sb.AppendLine("-- AUTO-GENERATED by APIMgr.ExportLua(), DO NOT EDIT");
            sb.AppendLine($"-- APIType: {apiType}");
            sb.AppendLine();

            foreach (var api in apis)
            {
                // APIType 决定模块名。签名中的 Result 声明本次调用返回给 Lua 的值。
                var inputParams = new List<Param>();
                // 候补动作有各自的结果键，失败也必须返回 false。
                string resultKey = api.FuncName switch { "Deploy" => "Deployed", "Recall" => "Recalled", _ => "Result" };
                string? resultType = resultKey == "Result" ? null : "Bool";
                foreach (var parameter in api.ParamsList)
                {
                    if (parameter.Name.Equals("Result", StringComparison.OrdinalIgnoreCase))
                        resultType = parameter.Type;
                    else
                        inputParams.Add(parameter);
                }

                var requiredParams = inputParams.Where(p => !p.IsOptional).ToList();
                var optionalParams = inputParams.Where(p => p.IsOptional).ToList();

                // 函数签名
                string allParamNames = string.Join(", ", inputParams.Select(p => p.Name));
                string signature = string.IsNullOrEmpty(allParamNames) ? "ctx" : $"ctx, {allParamNames}";

                sb.AppendLine($"--- {api.Desc}");
                string contextType = api.Method.GetParameters()[0].ParameterType == typeof(StoryContext)
                    ? nameof(StoryContext) : nameof(APIContext);
                sb.AppendLine($"--- @param ctx {contextType}");
                foreach (var p in inputParams)
                {
                    string luaType = GetLuaTypeAnnotation(p.Type);
                    string opt = p.IsOptional ? " (optional)" : "";
                    sb.AppendLine($"--- @param {p.Name} {luaType}{opt}");
                }
                if (resultType != null)
                    sb.AppendLine($"--- @return {GetLuaTypeAnnotation(resultType)}");

                sb.AppendLine($"{api.FuncName} = function({signature})");

                // 位移事件的 Direction 是已提交的实际方向。查询共边或触发下一次滑移不能覆盖它。
                bool hasDirection = inputParams.Any(p => p.Name == "Direction");
                if (hasDirection)
                    sb.AppendLine("    local movedDirection = ctx:GetObject(\"MovedCard\") and ctx:GetObject(\"Direction\")");

                // 必填参数
                foreach (var p in requiredParams)
                {
                    string val = WrapParamValue(p.Name, p.Type);
                    if (api.FuncName is "Deploy" or "Recall")
                        val += p.Name switch { "Keyword" => " or \"Any\"", "Landing" => " or \"Random\"", _ => "" };
                    sb.AppendLine($"    ctx:Set(\"{p.Name}\", {val})");
                }

                // 可选参数
                foreach (var p in optionalParams)
                {
                    string val = WrapParamValue(p.Name, p.Type);
                    // 同一上下文可连续选卡、滑移或施加修正，省略的参数不能沿用上次调用。
                    string fallback = (api.FuncName, p.Name) switch
                    {
                        ("SelectDirectionalCards", "Size") => "Any",
                        ("SlideCard", "Pick") => "All",
                        ("AddCardStatBuff", "Duration") => "Battle",
                        _ => null
                    };
                    if (fallback != null)
                        sb.AppendLine($"    ctx:Set(\"{p.Name}\", {val} or \"{fallback}\")");
                    else if (api.FuncName is "Deploy" or "Recall")
                        sb.AppendLine($"    ctx:Set(\"{p.Name}\", {val} or {(p.Type == "String" ? "\"\"" : "false")})");
                    else
                        sb.AppendLine($"    if {p.Name} ~= nil then ctx:Set(\"{p.Name}\", {val}) end");
                }

                sb.AppendLine($"    API:Execute(\"{api.FuncName}\", ctx)");

                if (hasDirection)
                    sb.AppendLine("    if movedDirection then ctx:Set(\"Direction\", movedDirection) end");
                if (resultType != null)
                    sb.AppendLine($"    return ctx:GetObject(\"{resultKey}\")");

                sb.AppendLine("end");
                sb.AppendLine();
            }

            string filePath = Path.Combine(dir, $"{scope}_{apiType}.lua");
            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
            LogMgr.Instance.Dbg("[APIMgr] ExportLua: 已生成 {0} ({1} 个函数)", filePath, apis.Count);
        }

        /// <summary>把 Lua 参数按签名类型包装为上下文值</summary>
        private static string WrapParamValue(string paramName, string type)
        {
            string lower = type.ToLowerInvariant();
            if (lower == "int" || lower == "float")
                return $"tonumber({paramName})";
            return paramName;
        }

        /// <summary>将 API 参数类型转换为 Lua 注解类型</summary>
        private static string GetLuaTypeAnnotation(string type)
        {
            string lower = type.ToLowerInvariant();
            return lower switch
            {
                "int" or "long" or "float" => "number",
                "string" => "string",
                "bool" => "boolean",
                _ => type
            };
        }
    }
}
