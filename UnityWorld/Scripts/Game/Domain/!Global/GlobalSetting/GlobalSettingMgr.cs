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
        var settings = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        try
        {
            using var file = File.OpenRead(_path);
            using var document = JsonDocument.Parse(file);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException($"{_path}: 根节点必须是数组。");

            int index = 0;
            foreach (var row in document.RootElement.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("Key", out var keyField)
                    || keyField.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(keyField.GetString()))
                    throw new InvalidDataException($"{_path}[{index}]: Key 必须是非空字符串。");

                string key = keyField.GetString()!;
                var fields = row.EnumerateObject().ToArray();
                if (fields.Length != 2)
                    throw new InvalidDataException($"{_path}: '{key}' 必须且只能填写一个值字段。");

                var field = fields[0].NameEquals("Key") ? fields[1] : fields[0];
                var value = field.Value;
                bool valid = field.Name switch
                {
                    "Value" => value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number)
                        && double.IsFinite(number),
                    "StringValue" => value.ValueKind == JsonValueKind.String,
                    "ListValue" => value.ValueKind == JsonValueKind.Array,
                    _ => false
                };
                if (!valid)
                    throw new InvalidDataException($"{_path}: '{key}' 的值字段 '{field.Name}' 或值类型无效。");

                // 配置值在 JSON 文档释放后仍需可读。
                if (!settings.TryAdd(key, value.Clone()))
                    throw new InvalidDataException($"{_path}: 重复的 Key '{key}'。");
                index++;
            }
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{_path}: {ex.Message}", ex);
        }

        _settings = settings;
        Instance = this;
    }

    /// <summary>读取必填的数值配置。</summary>
    public double GetNumber(string key) => GetValue(key, JsonValueKind.Number, "Value").GetDouble();

    /// <summary>读取必填的字符串配置。</summary>
    public string GetString(string key) => GetValue(key, JsonValueKind.String, "StringValue").GetString()!;

    /// <summary>读取必填的只读 JSON 数组，可按索引访问或枚举其中的值和对象。</summary>
    public JsonElement GetList(string key) => GetValue(key, JsonValueKind.Array, "ListValue");

    private JsonElement GetValue(string key, JsonValueKind kind, string fieldName)
    {
        if (!_settings.TryGetValue(key, out var value))
            throw new KeyNotFoundException($"{_path}: 找不到配置 '{key}'。");
        if (value.ValueKind != kind)
            throw new InvalidDataException($"{_path}: 配置 '{key}' 需要使用 '{fieldName}'。");
        return value;
    }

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
