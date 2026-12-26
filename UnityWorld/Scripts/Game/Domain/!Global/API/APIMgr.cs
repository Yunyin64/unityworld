using System.Collections;
using System.Reflection;
using UnityWorld.Game.Data;
using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// API 函数注册表管理器：注册所有可用的 Action 函数签名，
    /// 提供查询、校验、执行能力。
    /// 是 ActionDefine.Params 到运行时 ContextBase 的桥梁，
    /// 同时通过 [APIFunc] Attribute 反射扫描注册执行委托。
    /// </summary>
    public partial class APIMgr : IDomainMgrBase
    {
        /// <summary>当前 API 管理器</summary>
        public static APIMgr Instance { get; private set; }
        /// <summary>管理器名称</summary>
        public string Name => "APIMgr";
        /// <summary>API 注册表职责说明</summary>
        public string Desc => "API函数注册表：管理所有Action函数签名定义与执行委托";

        // ── 存储 ──────────────────────────────────────────────

        /// <summary>按函数名索引的签名表</summary>
        private readonly Dictionary<string, API> _apis = new();

        /// <summary>执行委托字典：funcName → 执行函数</summary>
        private readonly Dictionary<string, Action<ContextBase>> _handlers = new();

        // JSON 按类别绑定世界接口，Lua 条件也只能访问其中的查询。
        internal readonly Dictionary<(APIType Kind, string Name), API> WorldApis = [];

        /// <summary>角色和卡牌的选目标入口</summary>
        private APIDomainFunc Funcs = new APIDomainFunc();

        // ── 构造 ──────────────────────────────────────────────

        /// <summary>登记当前 API 管理器实例</summary>
        public APIMgr()
        {
            Instance = this;
        }

        // ── 注册 ──────────────────────────────────────────────

        /// <summary>
        /// 注册一个 API 函数定义
        /// </summary>
        public void Register(API api)
        {
            _apis[api.FuncName] = api;
        }

        // ── 查询 ──────────────────────────────────────────────

        /// <summary>
        /// 按函数名查询 API 定义，不存在返回 null
        /// </summary>
        public API Get(string funcName)
        {
            return _apis.TryGetValue(funcName, out var api) ? api : null;
        }

        /// <summary>
        /// 判断函数名是否已注册
        /// </summary>
        public bool Contains(string funcName)
        {
            return _apis.ContainsKey(funcName);
        }

        /// <summary>
        /// 获取所有已注册的 API
        /// </summary>
        public IEnumerable<API> GetAll() => _apis.Values;

        // ── 校验 ──────────────────────────────────────────────

        /// <summary>
        /// 校验 ActionDefine 的 params 个数是否符合注册的函数签名。
        /// 返回错误信息，合法时返回空字符串。
        /// </summary>
        public string Validate(string funcName, List<object>? paramValues)
        {
            if (!_apis.TryGetValue(funcName, out var api))
                return $"未注册的函数: {funcName}";

            int valueCount = paramValues?.Count ?? 0;
            if (valueCount < api.RequiredParamCount || valueCount > api.ParamCount)
                return $"函数 {funcName} 需要 {api.RequiredParamCount}~{api.ParamCount} 个参数，实际传入 {valueCount} 个";

            return "";
        }

        /// <summary>
        /// 将 ActionDefine 的 params 列表按注册的函数签名解析到 ContextBase 中。
        /// 按 ParamsList 顺序，将 params[i] 以 ParamName 为 key 写入 context。
        /// </summary>
        public ContextBase? ParseToContext(string funcName, List<object>? paramValues)
        {
            if (!_apis.TryGetValue(funcName, out var api)) return null;

            var ctx = new ContextBase();
            int count = Math.Min(api.ParamCount, paramValues?.Count ?? 0);
            for (int i = 0; i < count; i++)
            {
                string paramName = api.ParamsList[i].Name;
                object raw = paramValues![i];
                ctx.Set(paramName, raw);
            }
            return ctx;
        }

        // ── 执行 ──────────────────────────────────────────────

        /// <summary>
        /// 执行指定函数名的 Handler。
        /// 未注册的处理器给出提示。已注册的处理器保留原始调用栈，由发起操作的一方处理失败。
        /// </summary>
        public void Execute(string funcName, ContextBase ctx)
        {
            if (ctx is StoryContext story)
            {
                var api = story.IsCondition ? WorldApis[(APIType.Condition, funcName)] : _apis[funcName];
                story.BeginApi(api.Method.GetCustomAttribute<APIFuncAttribute>());
                _handlers[api.FuncName](story);
                story.EndApi();
                return;
            }

            if (!_handlers.TryGetValue(funcName, out var handler))
            {
                LogMgr.Instance.Warn("[APIMgr] Execute: 未注册的 Handler '{0}'，已跳过", funcName);
                return;
            }

            handler(ctx);
        }

        // ── 反射扫描 ──────────────────────────────────────────

        /// <summary>
        /// 扫描当前 Assembly 中所有带 [APIFunc] 的静态方法，
        /// 校验方法只接收 ContextBase 或其子类，返回 void 或 ContextBase 及其子类，
        /// 同时从 Attribute 的 ParamDefs 解析 API 签名定义，
        /// 一次性注册到 _handlers 和 _apis。
        /// </summary>
        private void ScanHandlers()
        {
            var assembly = Assembly.GetExecutingAssembly();
            int count = 0;

            foreach (var type in assembly.GetTypes())
            {
                foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    var attr = method.GetCustomAttribute<APIFuncAttribute>();
                    if (attr == null) continue;

                    // 校验方法签名：恰好 1 个参数且类型为 ContextBase 或其子类，返回 void 或 ContextBase 子类
                    var parameters = method.GetParameters();
                    bool validReturn = method.ReturnType == typeof(void) || typeof(ContextBase).IsAssignableFrom(method.ReturnType);
                    bool validParam = parameters.Length == 1 && typeof(ContextBase).IsAssignableFrom(parameters[0].ParameterType);
                    if (!validReturn || !validParam)
                    {
                        LogMgr.Instance.Warn("[APIMgr] ScanHandlers: 方法 {0}.{1} 签名不匹配（需要 static [void|ContextBase] Xxx(ContextBase/子类 ctx)），已跳过",
                            type.Name, method.Name);
                        continue;
                    }

                    if (_handlers.ContainsKey(attr.FuncName))
                    {
                        LogMgr.Instance.Warn("[APIMgr] ScanHandlers: FuncName '{0}' 重复注册（{1}.{2} 覆盖前者）",
                            attr.FuncName, type.Name, method.Name);
                    }

                    // 注册 Handler（支持返回值非 void 的方法，用 lambda 包装丢弃返回值）
                    Action<ContextBase> del;
                    if (method.ReturnType == typeof(void) && parameters[0].ParameterType == typeof(ContextBase))
                    {
                        del = (Action<ContextBase>)Delegate.CreateDelegate(typeof(Action<ContextBase>), method);
                    }
                    else
                    {
                        var capturedMethod = method;
                        // 反射分派时保留实际抛错的业务方法，避免套一层 TargetInvocationException。
                        del = ctx => capturedMethod.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [ctx], null);
                    }
                    _handlers[attr.FuncName] = del;

                    // 从 Attribute.ParamDefs 解析并注册 API 签名
                    var api = ParseApiFromAttribute(attr);
                    if (api != null)
                    {
                        api.Method = method; 
                        _apis[api.FuncName] = api;
                        if (attr.Scope is Scope.Npc or Scope.Global)
                            WorldApis[(attr.ApiType, api.FuncName)] = api;
                    }

                    count++;
                }
            }

            LogMgr.Instance.Dbg("[APIMgr] ScanHandlers 完成，已注册 {0} 个 Handler", count);
        }

        /// <summary>
        /// 从 APIFuncAttribute 的 ParamDefs 字符串数组解析出 API 签名定义。
        /// 格式：每个元素为 "ParamName:Type" 或 "?ParamName:Type"（可选参数）。
        /// </summary>
        private static API ParseApiFromAttribute(APIFuncAttribute attr)
        {
            var paramsList = new List<Param>();

            foreach (string raw in attr.ParamDefs)
            {
                bool isOptional = raw.StartsWith("?");
                string cleaned = isOptional ? raw.Substring(1) : raw;

                int colonIdx = cleaned.IndexOf(':');
                if (colonIdx <= 0 || colonIdx >= cleaned.Length - 1)
                {
                    LogMgr.Instance.Warn("[APIMgr] ParseApiFromAttribute: FuncName '{0}' 的参数 '{1}' 格式非法（应为 Name:Type），已跳过该参数",
                        attr.FuncName, raw);
                    continue;
                }

                string paramName = cleaned.Substring(0, colonIdx);
                string typeStr = cleaned.Substring(colonIdx + 1);

                paramsList.Add(new Param { Type = typeStr, Name = paramName, IsOptional = isOptional });
            }

            return new API(attr.FuncName, attr.Desc, paramsList);
        }

        // ── 生命周期 ──────────────────────────────────────────

        /// <summary>
        /// 初始化：反射扫描注册所有 [APIFunc] 标记的 Handler 和 API 签名
        /// </summary>
        public void Init()
        {
            ScanHandlers();
            // Lua 包装文件随 Data 发布；运行时不改写源码，开发工具可显式调用 ExportLua。
            LogMgr.Instance.Dbg("[APIMgr] 初始化完成，已注册 {0} 个API签名，{1} 个Handler", _apis.Count, _handlers.Count);
        }

        /// <summary>保留世界启动回调</summary>
        public void Begin() { }
        /// <summary>保留时步回调</summary>
        public void Tick(float deltaTime) { }
        /// <summary>保留帧更新回调</summary>
        public void Update() { }
        /// <summary>保留渲染回调</summary>
        public void Render(float dt) { }

        /// <summary>清空签名和处理器注册并释放实例</summary>
        public void End()
        {
            _apis.Clear();
            WorldApis.Clear();
            _handlers.Clear();
            Instance = null;
        }

        /// <summary>结束存档流程，无需写入注册表</summary>
        public IEnumerator Save() { yield break; }
        /// <summary>结束读档流程，注册表由初始化重建</summary>
        public IEnumerator Load() { yield break; }

        /// <summary>记录 API 注册概况及签名</summary>
        public void Log()
        {
            LogMgr.Instance.Dbg("=== {0} ===  {1}", Name, Desc);
            LogMgr.Instance.Dbg("  已注册API签名数量: {0}", _apis.Count);
            foreach (var api in _apis.Values)
            {
                string hasHandler = _handlers.ContainsKey(api.FuncName) ? " ✓Handler" : " ✗NoHandler";
                LogMgr.Instance.Dbg("    {0}{1}", api, hasHandler);
            }
            LogMgr.Instance.Dbg("  已注册Handler数量: {0}", _handlers.Count);
            // 输出有 Handler 但无签名的函数
            foreach (var funcName in _handlers.Keys)
            {
                if (!_apis.ContainsKey(funcName))
                {
                    LogMgr.Instance.Dbg("    Handler-only: {0}", funcName);
                }
            }
        }

        // ── TriggerDefineMgr 引用 ──────────────────────────────

        /// <summary>
        /// 获取 TriggerDefineMgr 单例
        /// </summary>
        public TriggerDefineMgr TriggerDefs => TriggerDefineMgr.Instance!;

        
        /// <summary>按指定范围名查询目标卡</summary>
        public List<StageCard> GetTargetCard(string key, APIContext ctx)
        {
           return Funcs.GetTargetCard(key,ctx);
        }

        /// <summary>按指定范围名查询目标角色</summary>
        public List<StageNpc> GetTargetNpc(string key, APIContext ctx)
        {
           return Funcs.GetTargetNpc(key,ctx);
        }

    }
}
