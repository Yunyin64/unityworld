#nullable enable
using System.Collections;
using System.Text.Json;

namespace UnityWorld.Game.Domain;

/// <summary>加载并查询当前世界的只读全局配置。</summary>
public sealed class GlobalSettingMgr : IDomainMgrBase
{
    private readonly string _path;
    private Dictionary<string, JsonElement> _settings = new(StringComparer.Ordinal);

    /// <summary>当前世界已加载的全局配置。</summary>
    public static GlobalSettingMgr? Instance { get; private set; }

    /// <summary>管理器名称。</summary>
    public string Name => nameof(GlobalSettingMgr);

    /// <summary>管理器职责说明。</summary>
    public string Desc => "全局只读配置";

    /// <summary>使用当前世界的数据目录。</summary>
    public GlobalSettingMgr(string baseDir)
    {
        _path = Path.Combine(baseDir, "Data", "GlobalSetting.json");
    }

    /// <summary>加载并校验全部配置，成功后发布给世界。</summary>
    public void Init()
    {
        using var file = File.OpenRead(_path);
        using var document = JsonDocument.Parse(file);
        // 保留整行，使用时按调用方需要的字段读取，格式有误由 JSON 读取器直接报告。
        _settings = document.RootElement.EnumerateArray().ToDictionary(
            row => row.GetProperty("Key").GetString()!, row => row.Clone(), StringComparer.Ordinal);
        Instance = this;
    }

    /// <summary>读取必填的数值配置。</summary>
    public double GetNumber(string key) => _settings[key].GetProperty("Value").GetDouble();

    /// <summary>读取必填的布尔开关。</summary>
    public bool GetBool(string key) => _settings[key].GetProperty("BoolValue").GetBoolean();

    /// <summary>读取必填的字符串配置。</summary>
    public string GetString(string key) => _settings[key].GetProperty("StringValue").GetString()!;

    /// <summary>读取必填的只读 JSON 数组，可按索引访问或枚举其中的值和对象。</summary>
    public JsonElement GetList(string key) => _settings[key].GetProperty("ListValue");

    /// <summary>清理当前世界的配置。</summary>
    public void End()
    {
        if (ReferenceEquals(Instance, this))
            Instance = null;
        _settings.Clear();
    }

    /// <inheritdoc />
    public void Begin() { }

    /// <inheritdoc />
    public void Tick(float deltaTime) { }

    /// <inheritdoc />
    public void Update() { }

    /// <inheritdoc />
    public void Render(float dt) { }

    /// <inheritdoc />
    public IEnumerator Save() { yield break; }

    /// <inheritdoc />
    public IEnumerator Load() { yield break; }
}
