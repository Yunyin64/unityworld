using System.Collections;
using NLua;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 游戏 Lua 管理器：管理执行环境，加载游戏脚本。
    /// </summary>
    public class LuaMgr : IDomainMgrBase
    {
        /// <summary>当前 Lua 管理器</summary>
        public static LuaMgr Instance { get; private set; }
        /// <summary>管理器名称</summary>
        public string Name => "LuaMgr";
        /// <summary>Lua 管理器职责说明</summary>
        public string Desc => "Lua运行时管理器：NLua State 生命周期、脚本加载";

        // ── Lua State ────────────────────────────────────────────

        /// <summary>本游戏持有的执行环境；Core 不保存跨游戏的静态 Lua State。</summary>
        private LuaRuntime _runtime;


        /// <summary>Lua 初始化脚本路径</summary>
        private readonly string _luaInitPath;

        // ── Hook 函数名 → EventId 映射表 ────────────────────────

        /// <summary>
        /// 约定的 Hook 函数名到 EventMgr 事件 ID 的映射。
        /// OnUse 不在此表中（由框架直接调用，不注册事件）。
        /// </summary>
        public static readonly Dictionary<string, string> HookToEventId = new();

        // ── 构造 ────────────────────────────────────────────────

        /// <summary>
        /// 构造 LuaMgr。
        /// </summary>
        /// <param name="baseDir">包含 Data 目录的宿主数据根目录。</param>
        public LuaMgr(string baseDir = null)
        {
            baseDir ??= AppContext.BaseDirectory;
            _luaInitPath = Path.Combine(baseDir, "Data", "LuaScripts", "Init.lua");
            Instance = this;
        }

        // ── 生命周期 ────────────────────────────────────────────

        /// <summary>
        /// 初始化：创建 Lua State，加载 Init.lua。
        /// </summary>
        public void Init()
        {
            _runtime = new LuaRuntime();

            // 加载 Init.lua（定义 CardBase、Attack 等全局函数）
            LoadInitScript();

            LogMgr.Instance.Dbg("[LuaMgr] 初始化完成，Lua State 已创建");
        }

        /// <summary>从触发器定义建立钩子名到事件编号的映射</summary>
        public void Begin()
        {
            var triggers = TriggerDefineMgr.Instance.GetAll().ToList();
            foreach (var trigger in triggers)
            {
                var id = trigger.ID;
                // 空触发只表示效果放在卡牌自身的结算入口。
                if (id == "trigger_none") continue;
                var funcname = id.Replace("trigger_", "");
                HookToEventId.Add(funcname, id);
            }
        }
        /// <summary>保留时步回调</summary>
        public void Tick(float deltaTime) { }
        /// <summary>保留帧更新回调</summary>
        public void Update() { }
        /// <summary>保留渲染回调</summary>
        public void Render(float dt) { }

        /// <summary>
        /// 销毁：Dispose Lua State。
        /// </summary>
        public void End()
        {
            HookToEventId.Clear();
            _runtime?.Dispose();
            _runtime = null;
            Instance = null;
        }

        /// <summary>结束存档流程，当前无写入</summary>
        public IEnumerator Save() { yield break; }
        /// <summary>结束读档流程，当前无读取</summary>
        public IEnumerator Load() { yield break; }

        /// <summary>记录 Lua 执行环境是否已创建</summary>
        public void Log()
        {
            LogMgr.Instance.Dbg("=== {0} ===  {1}", Name, Desc);
            LogMgr.Instance.Dbg("  Lua State: {0}", _runtime != null ? "Active" : "Null");
        }

        // ══════════════════════════════════════════════════════════
        //  Init.lua 加载
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// 加载 Data/LuaScripts/Init.lua，注册全局函数和 CardBase。
        /// </summary>
        private void LoadInitScript()
        {
            if (!File.Exists(_luaInitPath))
            {
                LogMgr.Instance.Err("[LuaMgr] Init.lua 不存在: {0}", _luaInitPath);
                return;
            }

            try
            {
                RegisterGlobals();
                RegisterEnumTables();

                // 设置 package.path，让 require 能找到 Data/LuaScripts/ 下的模块
                _runtime.AddModuleDirectory(Path.GetDirectoryName(_luaInitPath));

                DoFileUtf8(_luaInitPath);
                LogMgr.Instance.Dbg("[LuaMgr] Init.lua 加载成功");
            }
            catch (Exception ex)
            {
                LogMgr.Instance.Err("[LuaMgr] Init.lua 加载失败: {0}", ex.Message);
            }
        }

        /// <summary>
        /// 注入 C# 单例到 Lua 全局空间，供 Lua 脚本直接使用。
        /// 新增全局变量在此处统一注册。
        /// </summary>
        private void RegisterGlobals()
        {
            // 绑定哪些游戏能力由 Game 决定；Core 只执行显式注册。
            _runtime.RegisterGlobal("LuaMgr", this);
            _runtime.RegisterGlobal("KeywordMgr", KeywordMgr.Instance);
            _runtime.RegisterGlobal("LogMgr", LogMgr.Instance);
            _runtime.RegisterGlobal("API", APIMgr.Instance);
        }

        /// <summary>
        /// 反射扫描当前程序集所有 public enum，注册为 Lua 全局 table。
        /// 如 CombatCardPhase.Active、DamageType.Ci 等，Lua 侧直接用。
        /// </summary>
        private void RegisterEnumTables()
        {
            var assembly = typeof(LuaMgr).Assembly;
            var enumTypes = assembly.GetTypes()
                .Where(t => t.IsEnum && t.IsPublic);

            // 保持原游戏程序集的枚举集合，不能改成扫描 Core 自己的程序集。
            _runtime.RegisterEnums(enumTypes);

            LogMgr.Instance.Dbg("[LuaMgr] 枚举注册完成，共 {0} 个", enumTypes.Count());
        }

        // ══════════════════════════════════════════════════════════
        //  卡牌脚本加载
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// 检查指定卡牌是否有 Lua 脚本文件。
        /// </summary>
        public bool HasCardScript(string cardId)
        {
            var path = Path.Combine(CardDefineMgr.Instance.DataDir, "Lua", $"{cardId}.lua");
            return File.Exists(path);
        }

        /// <summary>
        /// 加载卡牌 Lua 脚本，每次调用返回独立的 card table（不缓存）。
        /// 脚本在全局环境中执行，可访问 Init.lua 中定义的所有全局函数。
        /// </summary>
        /// <param name="define">卡牌定义。纯程序构造的卡可以没有目录定义。</param>
        /// <returns>脚本 return 的 card table，加载失败返回 null</returns>
        public LuaTable LoadCardScript(CardDefine? define)
        {
            if (define == null) return null;
            if (_runtime == null)
            {
                LogMgr.Instance.Err("[LuaMgr] LoadCardScript: Lua State 未初始化");
                return null;
            }

            var filePath = Path.Combine(CardDefineMgr.Instance.DataDir, "Lua", $"{define.ID}.lua");
            if (!File.Exists(filePath))
            {
                LogMgr.Instance.Dbg("[LuaMgr] LoadCardScript: 找不到脚本文件 {0}.lua", define.ID);
                return null;
            }

            try
            {
                var results = DoFileUtf8(filePath);

                if (results != null && results.Length > 0 && results[0] is LuaTable cardTable)
                {
                    return cardTable;
                }
                else
                {
                    LogMgr.Instance.Warn("[LuaMgr] LoadCardScript '{0}': 脚本未 return table", define.ID);
                    return null;
                }
            }
            catch (Exception ex)
            {
                LogMgr.Instance.Err("[LuaMgr] LoadCardScript '{0}' 失败: {1}", define.ID, ex.Message);
                return null;
            }
        }

        // ══════════════════════════════════════════════════════════
        //  战斗 Modifier 脚本加载
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// 加载战斗 Modifier Lua 脚本，每次调用返回独立的 LuaTable（不缓存）。
        /// 脚本路径由 CombatNpcModifierDefineMgr.DataDir 提供，沿用既有数据目录。
        /// </summary>
        /// <param name="defineId">Modifier Define ID（如 "Burn"）</param>
        /// <returns>脚本 return 的 table，文件不存在或加载失败返回 null</returns>
        public LuaTable LoadModifierScript(string defineId)
        {
            if (_runtime == null)
            {
                LogMgr.Instance.Err("[LuaMgr] LoadModifierScript: Lua State 未初始化");
                return null;
            }

            var definitions = CombatNpcModifierDefineMgr.Instance;
            var define = definitions.Get(defineId);
            if (define == null) return null;

            var filePath = Path.Combine(definitions.DataDir, "Lua", $"{define.ID}.lua");
            if (!File.Exists(filePath)) return null;

            try
            {
                var buff = DoFileUtf8(filePath)?.FirstOrDefault() as LuaTable;
                if (buff == null)
                    LogMgr.Instance.Warn("[LuaMgr] LoadModifierScript '{0}': 脚本未 return table", defineId);
                return buff;
            }
            catch (Exception ex)
            {
                LogMgr.Instance.Err("[LuaMgr] LoadModifierScript '{0}' 失败: {1}", defineId, ex.Message);
                return null;
            }
        }

        // ══════════════════════════════════════════════════════════
        //  UTF-8 脚本加载（替代 DoFile，避免 GBK 乱码）
        // ══════════════════════════════════════════════════════════

        /// <summary>以 UTF-8 执行脚本文件并返回其结果</summary>
        internal object[] DoFileUtf8(string filePath)
        {
            return _runtime.ExecuteFile(filePath);
        }

        // ══════════════════════════════════════════════════════════
        //  LuaHooks 预扫描
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// 扫描 LuaTable 中所有函数引用，返回 hookName → LuaFunction 字典。
        /// 供 ILuaBindable 实现者在加载 env 后调用，将结果赋给 LuaHooks。
        /// env 为 null 时返回空字典。
        /// </summary>
        public static Dictionary<string, LuaFunction> ScanLuaHooks(LuaTable env)
        {
            // 保留旧调用入口，函数扫描本身由公共执行器完成。
            return LuaRuntime.ScanFunctions(env);
        }

    }
}
