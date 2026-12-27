using System.Text.Json;

namespace UnityWorld.Game.Save
{
    /// <summary>为管理器的无参数存读回调提供本次档案，并统一读写本地世界文件。</summary>
    public static partial class SaveMgr
    {
        private const string Extension = ".save.json";

        // 回调由世界线程同步驱动，其他线程不能借用正在处理的档案。
        [ThreadStatic] private static SaveModel? current;
        [ThreadStatic] private static bool writing;

        internal static void WithRecords(SaveModel model, bool write, Action visitManagers)
        {
            if (current != null) throw new InvalidOperationException("不能嵌套读写世界存档。");
            ValidateHeader(model, "本次操作");
            current = model;
            writing = write;
            tables = new(ReferenceEqualityComparer.Instance);
            try
            {
                if (!write) ValidateCardReferences();
                visitManagers();
                if (write) ValidateCardReferences();
            }
            finally
            {
                current = null;
                writing = false;
                tables = null;
                cardIndex = null;
            }
        }

        /// <summary>按管理器和成员名提交一份记录。提交后修改原集合不会改变这份存档。</summary>
        public static void Write<T>(string manager, string member, T value) where T : notnull
        {
            if (current == null || !writing) throw new InvalidOperationException("只能在保存世界时写入记录。");
            ArgumentException.ThrowIfNullOrWhiteSpace(manager);
            ArgumentException.ThrowIfNullOrWhiteSpace(member);
            ArgumentNullException.ThrowIfNull(value);
            if (!current.Managers.TryGetValue(manager, out var records))
                current.Managers.Add(manager, records = new());

            try
            {
                if (!records.TryAdd(member, JsonSerializer.SerializeToElement(value, SaveJson.Options)))
                    throw new InvalidOperationException($"重复写入存档记录 {manager}.{member}。");
            }
            catch (Exception error) when (error is JsonException or NotSupportedException)
            {
                throw new InvalidDataException($"存档记录 {manager}.{member} 无法写入：{error.Message}", error);
            }
        }

        /// <summary>读取必需记录。空集合是有效数据，缺少记录或类型不符时指出具体位置。</summary>
        public static T Read<T>(string manager, string member) where T : notnull
        {
            if (current == null || writing) throw new InvalidOperationException("只能在读取世界时取出记录。");
            return Decode<T>(manager, member, RequireRecord(manager, member));
        }

        private static T Decode<T>(string manager, string member, JsonElement data)
        {
            try
            {
                return data.Deserialize<T>(SaveJson.Options)!;
            }
            catch (Exception error) when (error is JsonException or NotSupportedException)
            {
                throw new InvalidDataException($"存档记录 {manager}.{member} 无法读取：{error.Message}", error);
            }
        }

        private static JsonElement RequireRecord(string manager, string member)
        {
            if (!current!.Managers.TryGetValue(manager, out var records) || records == null ||
                !records.TryGetValue(member, out var data) || data.ValueKind == JsonValueKind.Null)
                throw new InvalidDataException($"缺少存档记录 {manager}.{member}。");
            return data;
        }

        private static string SlotPath(string directory, string slot)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directory);
            ArgumentException.ThrowIfNullOrWhiteSpace(slot);
            if (slot is "." or ".." || slot.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new ArgumentException("存档名只能是单个文件名。", nameof(slot));
            return Path.Combine(directory, slot + Extension);
        }

        /// <summary>列出指定目录的正式档名，忽略写入中断留下的临时文件。</summary>
        public static string[] ListSlots(string directory)
        {
            if (!Directory.Exists(directory)) return [];
            return Directory.EnumerateFiles(directory, "*" + Extension)
                .Select(path => Path.GetFileName(path)[..^Extension.Length])
                .Where(slot => !string.IsNullOrWhiteSpace(slot) && slot is not ("." or ".."))
                .Order(StringComparer.Ordinal).ToArray();
        }

        /// <summary>选择和确认删除时使用的文件信息。</summary>
        public sealed record SlotInfo(string Name, DateTime LastWriteUtc, long ByteCount);

        /// <summary>只列出正式存档的文件信息。读取内容时再检查数据，首页不按版本筛选。</summary>
        public static SlotInfo[] ListSlotInfo(string directory)
        {
            var slots = new List<SlotInfo>();
            foreach (string name in ListSlots(directory))
            {
                var file = new FileInfo(SlotPath(directory, name));
                if (file.Exists) slots.Add(new SlotInfo(name, file.LastWriteTimeUtc, file.Length));
            }
            return slots.OrderByDescending(slot => slot.LastWriteUtc)
                .ThenBy(slot => slot.Name, StringComparer.Ordinal).ToArray();
        }

        /// <summary>只删除指定的正式手动档。确认期间文件发生变化时保留文件，要求重新选择。</summary>
        public static void DeleteSlot(string directory, SlotInfo selected)
        {
            var file = new FileInfo(SlotPath(directory, selected.Name));
            if (!file.Exists || file.LastWriteTimeUtc != selected.LastWriteUtc || file.Length != selected.ByteCount)
                throw new IOException($"「{selected.Name}」已变更或移走，请重新选择。");
            file.Delete();
        }

        internal static void WriteFile(string directory, string slot, SaveModel model, bool overwrite = true)
        {
            string path = SlotPath(directory, slot);
            if (!overwrite && File.Exists(path))
                throw new IOException($"「{slot}」已经存在。请换个名字，或在列表中选中它再确认覆盖。");
            Directory.CreateDirectory(directory);
            // 在同一目录完整写出并关闭后才替换，首次保存和覆盖走同一路径。
            string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (stream)
                {
                    JsonSerializer.Serialize(stream, model);
                    stream.Flush(flushToDisk: true);
                }
                // 新建档案时，即便写临时文件期间出现同名档也不能替换它。
                File.Move(temporary, path, overwrite);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        internal static SaveModel ReadFile(string directory, string slot)
        {
            string path = SlotPath(directory, slot);
            using var stream = File.OpenRead(path);
            SaveModel? model;
            try
            {
                using var document = JsonDocument.Parse(stream);
                CheckUniqueKeys(document.RootElement, slot);
                model = document.RootElement.Deserialize<SaveModel>(SaveJson.Options);
            }
            catch (JsonException error)
            {
                throw new InvalidDataException($"存档「{slot}」内容不完整或格式错误：{error.Message}", error);
            }
            ValidateHeader(model, slot);
            return model;
        }
    }
}
