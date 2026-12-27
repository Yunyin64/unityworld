using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using UnityWorld.Game.Data;

namespace Xianxia.Client.Templates;

internal static partial class TemplateCardStore
{
    // 共用功法的保存锁，避免检查引用期间另一窗口提交新功法。
    internal static IEnumerable<(CultivationDefine Method, int Level)> References(TemplateCatalog catalog, string id)
    {
        foreach (var method in catalog.Cultivations)
        {
            if (method.BackpackShape == id) yield return (method, 1);
            foreach (var entry in method.BackpackLevels.Where(entry => entry.BackpackShape == id))
                yield return (method, entry.Level);
        }
    }

    internal static TemplateCatalog SaveShape(TemplateCatalog catalog, ShapeDefine shape, string? originalId)
    {
        if (shape.Type != ShapeType.Backpack || string.IsNullOrWhiteSpace(shape.ID))
            throw new InvalidDataException("请填写背包形状 ID。");
        shape.Validate();
        var original = originalId == null ? null : catalog.GetShape(originalId);
        if (originalId == null && catalog.GetShape(shape.ID) != null)
            throw new InvalidDataException($"形状 ID {shape.ID} 已存在，请另选 ID。");
        if (originalId != null && (original?.Type != ShapeType.Backpack || originalId != shape.ID))
            throw new InvalidDataException("只能原地修改相同 ID 的背包，请用另存为创建新形状。");

        string lockPath = Path.Combine(catalog.DataRoot, "Data", "Card", "NewCard.json");
        if (OperatingSystem.IsWindows()) lockPath = lockPath.ToUpperInvariant();
        using var mutex = new Mutex(false, "Xianxia.TemplateCard." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lockPath))));
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(2))) throw new IOException("另一窗口正在保存，请稍后重试。");
        }
        catch (AbandonedMutexException) { /* 已接管锁，仍需核对文件指纹。 */ }

        var source = catalog.GetSource("Shape", shape.ID);
        string path = source == null ? Path.Combine(catalog.DataRoot, "Data", "Shape", "gongfa.json")
            : Path.GetFullPath(source.File, catalog.DataRoot);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string backup = temp + ".bak";
        try
        {
            catalog.AssertDiskUnchanged();
            foreach (var (method, level) in References(catalog, shape.ID))
                method.GetBackpackDefinition(level, catalog.GetCard(method.ID), id => id == shape.ID ? shape : catalog.GetShape(id));

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var records = ReadCards(path);
            int? index = source?.Index - 1;
            var row = index is int i
                ? ApplyEdits(records.RootElement[i], original!, shape, "DisplayName", "Cells", "CellOverrides")
                : JsonSerializer.SerializeToElement(new { shape.ID, Type = "Backpack", shape.DisplayName, shape.Cells, shape.CellOverrides }, TemplateJson.Options);
            WriteCards(temp, records.RootElement, index, row);
            catalog.AssertDiskUnchanged();
            bool exists = File.Exists(path);
            if (exists) File.Replace(temp, path, backup);
            else File.Move(temp, path);
            try
            {
                var refreshed = TemplateCatalog.Load(catalog.DataRoot, catalog.Appearance);
                DeleteStagingFile(backup);
                return refreshed;
            }
            catch
            {
                if (exists) File.Replace(backup, path, null);
                else File.Delete(path);
                throw;
            }
        }
        finally
        {
            DeleteStagingFile(temp);
            mutex.ReleaseMutex();
        }
    }
}
