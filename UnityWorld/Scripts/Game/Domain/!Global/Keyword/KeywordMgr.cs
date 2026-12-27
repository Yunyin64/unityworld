using System.Collections;
using NLua;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain;

/// <summary>按关键词定义绑定 Lua，维护当前生效的行为和来源。</summary>
public sealed class KeywordMgr : IDomainMgrBase
{
    private readonly string _baseDir;
    private readonly Dictionary<string, (KeywordDefine Definition, LuaTable Behavior, bool Scan, bool Event)> _entries = new(StringComparer.Ordinal);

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

    /// <summary>Lua 环境就绪后，按定义绑定脚本返回的行为表。</summary>
    public void Init()
    {
        foreach (var definition in GameDataMgr.Instance.Keywords.GetAll().OrderBy(word => word.ID, StringComparer.Ordinal))
        {
            var path = Path.Combine(_baseDir, "Data", "LuaScripts", "Keywords", definition.Script);
            var behavior = LuaMgr.Instance.LoadScriptTable(path);
            if (behavior != null) RegisterKeyword(definition, behavior);
        }
    }

    /// <summary>注册或覆盖行为，记录当前来源。主词只替换事件时继承原有生命周期。</summary>
    public void RegisterKeyword(KeywordDefine definition, LuaTable behavior)
    {
        var id = definition.ID;
        if (GameDataMgr.Instance.Keywords.Get(id)?.IsMain == true && behavior["Lifecycle"] == null &&
            _entries.TryGetValue(id, out var previous))
            behavior["Lifecycle"] = previous.Behavior["Lifecycle"];
        // 注册时读取主词提供的发动入口，避免每次分灵、每个 Tick 都跨 Lua 查表。
        using var lifecycle = behavior["Lifecycle"] as LuaTable;
        using var scan = lifecycle?["CanCommitScan"] as LuaFunction;
        using var onEvent = lifecycle?["CanCommitEvent"] as LuaFunction;
        _entries[id] = (definition, behavior, scan != null, onEvent != null);
    }

    /// <summary>枚举当前生效的关键词及其脚本来源。</summary>
    public IEnumerable<KeywordDefine> GetAll() => _entries.Values.Select(entry => entry.Definition);

    /// <summary>查询关键词行为，未注册时返回 null。</summary>
    public LuaTable GetKeyword(string id) => _entries.GetValueOrDefault(id).Behavior;

    /// <summary>从当前生效的关键词定义读取拼点能力。</summary>
    internal bool StartsContest(string id) => _entries.GetValueOrDefault(id).Definition?.StartsContest == true;

    internal bool CanUseAtScan(string id) => _entries[id].Scan;
    internal bool CanUseOnEvent(string id) => _entries[id].Event;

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

            var results = LuaRuntime.Call(func, card);
            if (results is [true, ..]) added.Add(id);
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
