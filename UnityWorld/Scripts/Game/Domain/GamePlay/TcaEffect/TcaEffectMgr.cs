using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>管理手动制卡时的 TCA 效果拼装。</summary>
    public sealed partial class TcaEffectMgr : IGameplayMgrBase
    {
        private sealed record CatalogFile(string Source, JsonElement Root);
        private sealed record CatalogSnapshot(IReadOnlyDictionary<string, CatalogFile> Files,
            TcaCompositionDefine Composition, TcaSlotCatalog Slots, Dictionary<string, ShapeDefine> Shapes,
            TcaCostCatalog Costs);

        private static TcaEffectMgr? instance;
        private readonly string dataRoot;
        private readonly object catalogLock = new();
        private CatalogSnapshot? catalog;

        /// <summary>当前已初始化的效果拼装玩法。</summary>
        public static TcaEffectMgr? Instance => Volatile.Read(ref instance);

        /// <summary>管理器名称。</summary>
        public string Name => nameof(TcaEffectMgr);

        /// <summary>管理器职责说明。</summary>
        public string Desc => "按模式和模板拼装卡牌效果";

        /// <summary>记录制卡所用的数据根目录。</summary>
        /// <param name="dataRoot">包含 Data 子目录的游戏根目录。</param>
        public TcaEffectMgr(string dataRoot)
        {
            this.dataRoot = Path.GetFullPath(dataRoot);
        }

        /// <summary>将本实例登记为当前玩法。</summary>
        public void Init() => Interlocked.Exchange(ref instance, this);

        /// <summary>世界启动回调。</summary>
        public void Begin() { }

        /// <summary>世界时步回调。效果拼装由制卡操作发起。</summary>
        public void Tick(float deltaTime) { }

        /// <summary>帧更新回调。</summary>
        public void Update() { }

        /// <summary>渲染回调。</summary>
        public void Render(float dt) { }

        /// <summary>释放本实例的素材快照，以及仍由它持有的玩法入口。</summary>
        public void End()
        {
            lock (catalogLock)
                catalog = null;

            // 世界与制卡工具可以先后接手，旧宿主退出时只注销自己。
            Interlocked.CompareExchange(ref instance, null, this);
        }

        /// <summary>输出玩法职责、数据根目录和已载入的素材文件数。</summary>
        public void Log() => LogMgr.Instance?.Dbg("[{0}] {1}，数据根目录 {2}，素材文件 {3} 个",
            Name, Desc, dataRoot, catalog?.Files.Count ?? 0);

        /// <summary>在一次制卡操作开始时取快照，整批共用这份内容。</summary>
        private CatalogSnapshot CurrentCatalog()
        {
            lock (catalogLock)
            {
                var sources = ReadCatalogSources().ToArray();
                if (catalog != null && catalog.Files.Count == sources.Length &&
                    sources.All(file => catalog.Files.TryGetValue(file.Path, out var cached) && cached.Source == file.Source))
                    return catalog;

                var next = new Dictionary<string, CatalogFile>(StringComparer.Ordinal);
                var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip };
                foreach (var (path, source) in sources)
                {
                    try
                    {
                        using var json = JsonDocument.Parse(source, options);
                        if (json.RootElement.ValueKind != JsonValueKind.Array)
                            throw new InvalidDataException($"TCA 文件 {path} 的根节点应为数组。");
                        next.Add(path, new CatalogFile(source, json.RootElement.Clone()));
                    }
                    catch (JsonException ex)
                    {
                        throw new InvalidDataException($"TCA 文件 {path} 解析失败：{ex.Message}", ex);
                    }
                }

                string directory = Path.Combine(dataRoot, "Data");
                var global = next[Path.Combine(directory, TcaCompositionDefine.SettingsFile)].Root;
                var composition = TcaCompositionDefine.Read(global, directory);
                var slots = new TcaSlotCatalog(directory, next.Keys);
                // 只读取本批次已解析的定义，制卡工具不替换世界的 ShapeDefineMgr.Instance。
                var shapes = new Dictionary<string, ShapeDefine>(StringComparer.Ordinal);
                foreach (var (path, file) in next.Where(p => Path.GetDirectoryName(p.Key) == Path.Combine(directory, "Shape")))
                foreach (var item in file.Root.EnumerateArray())
                {
                    var id = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("ID", out var key) ? key.ToString() : "";
                    ShapeDefine shape;
                    try { shape = item.Deserialize<ShapeDefine>() ?? throw new JsonException("空形状"); }
                    catch (JsonException ex) { throw new InvalidDataException($"{path} 形状 {id}：{ex.Message}", ex); }
                    if (string.IsNullOrWhiteSpace(shape.ID) || !shapes.TryAdd(shape.ID, shape))
                        throw new InvalidDataException($"{path} 形状 ID 为空或重复：{id}。");
                    if (!float.IsFinite(shape.Weight) || shape.Weight < 0)
                        throw new InvalidDataException($"{path} 形状 {id} 的 Weight 必须是有限非负数。");
                }
                var costs = new TcaCostDefineMgr(Path.Combine(directory, "TcaCost"));
                costs.LoadSnapshot(next.Where(p => Path.GetDirectoryName(p.Key) == Path.Combine(directory, "TcaCost"))
                    .Select(p => (p.Key, p.Value.Root)));
                // 策划可能正在保存多个文件。仅在文件集合和内容都稳定时发布整份快照。
                if (!sources.SequenceEqual(ReadCatalogSources()))
                    throw new IOException("读取期间 TCA 素材发生变化，请重新刷新。");

                return catalog = new CatalogSnapshot(next.AsReadOnly(), composition, slots, shapes, new TcaCostCatalog(costs));
            }
        }

        private IEnumerable<(string Path, string Source)> ReadCatalogSources()
        {
            string directory = Path.Combine(dataRoot, "Data");
            string global = Path.Combine(directory, TcaCompositionDefine.SettingsFile);
            yield return (global, File.ReadAllText(global));

            // 与正式定义管理器一致，只取各素材目录顶层的 JSON。空目录代表尚无此类素材。
            foreach (string name in new[] { "Trigger", "Action", "Condition", "Shape", "TcaCost" })
            {
                string folder = Path.Combine(directory, name);
                if (!Directory.Exists(folder)) continue;
                foreach (string path in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal))
                    yield return (path, File.ReadAllText(path));
            }
        }
    }
}
