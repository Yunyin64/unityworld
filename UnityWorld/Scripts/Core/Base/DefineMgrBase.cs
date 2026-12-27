using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Core;

/// <summary>
/// DefineMgr 泛型基类：统一 JSON 数据管理器的加载与查询逻辑。
/// 构造时传入路径（文件或文件夹均可），Load 时自动判断。
/// </summary>
public abstract class DefineMgrBase<TDefine> : IDataMgrBase<TDefine> where TDefine : DefineBase
{
    private Dictionary<string, TDefine> _dict = [];
    private readonly string _path;
    private JsonSerializerOptions _jsonOpts;

    /// <summary>数据目录路径（若构造时传入的是文件则取其所在目录）</summary>
    public string DataDir => Directory.Exists(_path) ? _path : Path.GetDirectoryName(_path);

    /// <summary>日志前缀，默认取子类类名</summary>
    protected virtual string MgrName => GetType().Name;

    /// <summary>需要完整索引的定义可在加载错误或重复 ID 时终止加载。</summary>
    protected virtual bool RejectInvalidDefinitions => false;

    /// <summary>
    /// 构造函数，接收数据路径（支持 .json 文件或文件夹）
    /// </summary>
    protected DefineMgrBase(string path)
    {
        _path = path;
        _jsonOpts = CreateJsonOptions();
    }

    /// <summary>
    /// 创建 JSON 反序列化选项。子类可 override 以添加 Converter 等。
    /// </summary>
    protected virtual JsonSerializerOptions CreateJsonOptions() => new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: true) },
    };

    /// <summary>加载后钩子，子类可重写</summary>
    protected virtual void OnLoaded() { }

    // ── IDataMgrBase ─────────────────────────────────────────

    public void Load() => Load(_path);

    /// <summary>从指定路径加载（支持 .json 文件或文件夹）</summary>
    public virtual void Load(string path) => LoadPath<TDefine>(path, AddDefine);

    // ── 核心加载逻辑 ────────────────────────────────────────

    /// <summary>混合定义可以按共同基类读入，登记时按类型分表，并取得来源路径。</summary>
    protected void LoadPath<TEntry>(string path, Action<TEntry, string> register,
        SearchOption search = SearchOption.TopDirectoryOnly) where TEntry : DefineBase
    {
        _dict.Clear();

        if (File.Exists(path))
        {
            LoadSingleFile(path, register);
        }
        else if (Directory.Exists(path))
        {
            var files = Directory.GetFiles(path, "*.json", search);
            if (files.Length == 0)
                LogMgr.Instance.Warn("[{0}] 警告：文件夹 {1} 下没有 JSON 文件", MgrName, path);
            // 跨文件的反向关联依赖定义顺序。其他表仍按原有的顶层枚举顺序加载。
            if (search == SearchOption.AllDirectories) Array.Sort(files, StringComparer.Ordinal);
            foreach (var file in files)
                LoadSingleFile(file, register);
        }
        else
        {
            LogMgr.Instance.Warn("[{0}] 警告：路径不存在 {1}，数据为空", MgrName, path);
            return;
        }

        OnLoaded();
        LogMgr.Instance?.Dbg("[{0}] 加载完成：共 {1} 条定义", MgrName, _dict.Count);
    }

    private void LoadSingleFile<TEntry>(string filePath, Action<TEntry, string> register)
    {
        var text = File.ReadAllText(filePath);
        if (string.IsNullOrWhiteSpace(text))
        {
            LogMgr.Instance?.Dbg("[{0}] 跳过空文件：{1}", MgrName, Path.GetFileName(filePath));
            return;
        }

        try
        {
            var list = JsonSerializer.Deserialize<List<TEntry>>(text, _jsonOpts);
            if (list == null && RejectInvalidDefinitions)
                throw new InvalidOperationException("定义根节点必须是数组。");
            if (list == null || list.Count == 0) return;

            foreach (var define in list)
            {
                register(define, filePath);
            }
        }
        catch (Exception ex)
        {
            if (RejectInvalidDefinitions)
                throw new InvalidOperationException($"[{MgrName}] {Path.GetFileName(filePath)}：{ex.Message}", ex);
            LogMgr.Instance.Err("[{0}] 加载失败：{1}\n{2}", MgrName, Path.GetFileName(filePath), ex.Message);
        }
    }

    /// <summary>登记定义，并沿用 JSON 加载时的 ID 校验和重复处理。</summary>
    internal void AddDefine(TDefine define, string sourceFile)
    {
        if (RejectInvalidDefinitions && string.IsNullOrWhiteSpace(define?.ID))
            throw new InvalidOperationException("定义缺少 ID。");
        if (string.IsNullOrEmpty(define.ID)) return;

        if (_dict.ContainsKey(define.ID))
        {
            if (RejectInvalidDefinitions)
                throw new InvalidOperationException($"重复 ID：{define.ID}。");
            LogMgr.Instance.Warn("[{0}] 重复 ID '{1}'（文件 {2}），已跳过", MgrName, define.ID, sourceFile);
            return;
        }
        _dict[define.ID] = define;
    }

    // ── IDataMgrBase<TDefine> 查询接口 ──────────────────────

    public TDefine Get(string id)
        => _dict.TryGetValue(id, out var t) ? t : null;

    /// <summary>解析必需的定义引用，编号不存在时保留字典的原始错误和缺失的键。</summary>
    protected TDefine GetRequired(string id) => _dict[id];

    public IEnumerable<TDefine> GetAll() => _dict.Values;

    public bool Contains(string id) => _dict.ContainsKey(id);

    public IEnumerable<TDefine> Query(Func<TDefine, bool> predicate)
        => _dict.Values.Where(predicate);
}
