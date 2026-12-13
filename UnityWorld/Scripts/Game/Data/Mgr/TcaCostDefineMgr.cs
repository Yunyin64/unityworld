using System.Text.Json;

namespace UnityWorld.Game.Data
{
    /// <summary>按 ID 登记制卡费用定义。世界和离线制卡各自持有目录。</summary>
    public sealed class TcaCostDefineMgr : DefineMgrBase<TcaCostDefine>
    {
        /// <summary>从指定目录加载费用结构。</summary>
        public TcaCostDefineMgr(string path) : base(path) { }

        protected override bool RejectInvalidDefinitions => true;

        protected override void OnLoaded()
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in GetAll())
                row.Validate($"{DataDir} {row.ID}", keys);
        }

        // 工作台必须用同批已读的文件，不能在重载中途重新打开磁盘上的费用表。
        internal void LoadSnapshot(IEnumerable<(string Path, JsonElement Root)> files)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (path, root) in files)
            {
                string file = Path.GetFileNameWithoutExtension(path);
                if (!file.StartsWith("Cost", StringComparison.Ordinal) || !int.TryParse(file.AsSpan(4), out int total) || total < 1)
                    throw new InvalidDataException($"{path} 应按总费命名，如 Cost3.json。");
                int index = 0;
                foreach (var item in root.EnumerateArray())
                {
                    string source = $"{path}[{index++}]";
                    if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("ID", out var id)) source += $" {id}";
                    try
                    {
                        var row = item.Deserialize<TcaCostDefine>() ?? throw new JsonException("空行");
                        row.Validate(source, keys);
                        if (row.Total != total) throw new InvalidDataException($"{source} 费用总量应为 {total}。");
                        AddDefine(row, path);
                    }
                    catch (Exception ex) when (ex is JsonException or InvalidOperationException)
                    {
                        throw new InvalidDataException($"{source}：{ex.Message}", ex);
                    }
                }
            }
        }
    }
}
