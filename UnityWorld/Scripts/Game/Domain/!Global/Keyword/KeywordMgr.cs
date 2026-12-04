using System.Collections;
using System.Text.Json;
using NLua;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain;

/// <summary>加载关键词定义，维护当前生效的行为和来源。</summary>
public sealed class KeywordMgr : IDomainMgrBase
{
    private readonly string _baseDir;
    private readonly Dictionary<string, (KeywordDefine Definition, LuaTable Behavior)> _entries = new(StringComparer.Ordinal);

    /// <summary>当前世界的关键词管理器。</summary>
    public static KeywordMgr Instance { get; private set; }

    /// <summary>创建世界的关键词注册表。</summary>
    public KeywordMgr(string baseDir)
    {
        _baseDir = baseDir;
        Instance = this;
    }

    /// <summary>管理器名称。</summary>
    public string Name => nameof(KeywordMgr);
    /// <summary>管理器职责。</summary>
    public string Desc => "关键词定义和行为绑定";

    /// <summary>世界与编辑器共用的词表入口，无需启动 Lua。</summary>
    public static IReadOnlyDictionary<string, KeywordDefine> ReadDefinitions(string baseDir)
    {
        var file = Path.Combine(baseDir, "Data", "KeywordDefines.json");
        var definitions = JsonSerializer.Deserialize<List<KeywordDefine>>(File.ReadAllText(file))
            ?? throw new InvalidDataException($"{file} 必须是关键词数组。");
        var result = new SortedDictionary<string, KeywordDefine>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            if (string.IsNullOrWhiteSpace(definition?.ID) || string.IsNullOrWhiteSpace(definition.Script))
                throw new InvalidDataException($"{file} 有条目缺少 ID 或 Script。");
            if (!result.TryAdd(definition.ID, definition))
                throw new InvalidDataException($"{file} 重复定义关键词 {definition.ID}。");
        }
        return result;
    }

    /// <summary>Lua 环境就绪后，按定义绑定脚本返回的行为表。</summary>
    public void Init()
    {
        foreach (var definition in ReadDefinitions(_baseDir).Values)
        {
            var path = Path.Combine(_baseDir, "Data", "LuaScripts", "Keywords", definition.Script);
            try
            {
                var behavior = LuaMgr.Instance.DoFileUtf8(path)?.FirstOrDefault() as LuaTable
                    ?? throw new InvalidDataException("脚本必须返回行为表。");
                RegisterKeyword(definition, behavior);
            }
            catch (Exception ex)
            {
                // 单个脚本出错时保留其余词的行为，日志能定位到声明与脚本。
                LogMgr.Instance.Err("[KeywordMgr] 关键词 {0} 加载失败：{1}，{2}", definition.ID, path, ex.Message);
            }
        }
    }

    /// <summary>注册或覆盖行为，记录当前来源。主词只替换事件时继承原有生命周期。</summary>
    public void RegisterKeyword(KeywordDefine definition, LuaTable behavior)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(behavior);
        ArgumentException.ThrowIfNullOrWhiteSpace(definition.ID);
        ArgumentException.ThrowIfNullOrWhiteSpace(definition.Script);
        var id = definition.ID;
        bool main = CardKeywordRoles.IsMain(id);
        if (behavior["Main"] is bool declared && declared != main)
            throw new InvalidOperationException($"Keyword '{id}' 的 Main 标记与卡牌角色定义不符。");
        behavior["Main"] = main;
        if (main && behavior["Lifecycle"] == null && _entries.TryGetValue(id, out var previous))
            behavior["Lifecycle"] = previous.Behavior["Lifecycle"];
        _entries[id] = (definition, behavior);
    }

    /// <summary>枚举当前生效的关键词及其脚本来源。</summary>
    public IEnumerable<KeywordDefine> GetAll() => _entries.Values.Select(entry => entry.Definition);

    /// <summary>查询关键词行为，未注册时返回 null。</summary>
    public LuaTable GetKeyword(string id) => _entries.GetValueOrDefault(id).Behavior;

    /// <summary>
    /// 遍历所有已注册 Keyword，调用 CheckCondition(card)，
    /// 返回 true 则为该卡添加对应 keyword。单 pass，不允许依赖其他 keyword。
    /// </summary>
    public List<string> RunKeywordConditions(object card)
    {
        var added = new List<string>();
        foreach (var (id, entry) in _entries)
        {
            using var func = entry.Behavior["CheckCondition"] as LuaFunction;
            if (func == null) continue;

            try
            {
                var results = LuaRuntime.Call(func, card);
                if (results != null && results.Length > 0 && results[0] is bool b && b)
                {
                    added.Add(id);
                }
            }
            catch (Exception ex)
            {
                LogMgr.Instance.Err("[KeywordMgr] Keyword '{0}' CheckCondition 异常: {1}", id, ex.Message);
            }
        }
        return added;
    }

    /// <summary>在 Lua 状态关闭前释放注册表引用。</summary>
    public void End()
    {
        _entries.Clear();
        Instance = null;
    }

    void IDomainMgrBase.Begin() { }
    void IDomainMgrBase.Tick(float deltaTime) { }
    void IDomainMgrBase.Update() { }
    void IDomainMgrBase.Render(float dt) { }
    IEnumerator IDomainMgrBase.Save() { yield break; }
    IEnumerator IDomainMgrBase.Load() { yield break; }
}
