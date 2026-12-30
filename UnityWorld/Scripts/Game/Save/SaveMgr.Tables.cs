using System.Collections.Concurrent;
using System.Reflection;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Save;

public static partial class SaveMgr
{
    // 只缓存成员访问方式。系统、待恢复行和重复提交检查都只属于本次操作。
    private static readonly ConcurrentDictionary<Type, (MemberInfo Member, SaveTableMode Mode)[]> tableMembers = new();
    [ThreadStatic] private static Dictionary<ISaveTable, object?>? tables;

    private static IEnumerable<(string Name, ISaveTable Table)> GetTables(object manager)
    {
        var members = tableMembers.GetOrAdd(manager.GetType(), static type =>
            type.GetMembers(BindingFlags.Public | BindingFlags.Instance).Where(member => member switch
            {
                PropertyInfo property => property.CanRead && property.GetIndexParameters().Length == 0 &&
                    typeof(ISaveTable).IsAssignableFrom(property.PropertyType),
                FieldInfo field => typeof(ISaveTable).IsAssignableFrom(field.FieldType),
                _ => false
            }).Select(member => (member, member.GetCustomAttribute<SaveTableAttribute>()?.Mode ?? SaveTableMode.Automatic))
            .ToArray());

        foreach (var (member, mode) in members)
        {
            if (mode == SaveTableMode.Derived) continue;
            var value = member is PropertyInfo property ? property.GetValue(manager) : ((FieldInfo)member).GetValue(manager);
            if (value is not ISaveTable table)
                throw new InvalidOperationException($"存档系统 {manager.GetType().Name}.{member.Name} 尚未装配。");
            if (!tables!.TryAdd(table, null))
                throw new InvalidOperationException($"重复处理存档表 {manager.GetType().Name}.{member.Name}。");
            if (mode == SaveTableMode.Manual)
            {
                RequireRecord(manager.GetType().Name, member.Name);
                continue;
            }
            yield return (member.Name, table);
        }
    }

    /// <summary>按成员名提交正式系统表。管理器先用 Write 单独提交标为 Manual 的同名记录。</summary>
    public static void WriteAllTables(object manager)
    {
        if (current == null || !writing) throw new InvalidOperationException("只能在保存世界时收集系统表。");
        var ids = manager switch
        {
            NpcMgr npcs => npcs.GetAll().Select(npc => npc.Id).ToHashSet(),
            SectMgr sects => sects.GetAll().Select(sect => sect.Id).ToHashSet(),
            CardMgr cards => FormalCardIds(cards),
            _ => null
        };
        foreach (var (name, table) in GetTables(manager))
            table.Write(manager.GetType().Name, name, ids);
    }

    // 模板装配也会登记卡和关联数据。只排除临时角色名下的卡，保留独立的世界卡。
    internal static HashSet<int> FormalCardIds(CardMgr cards)
    {
        var ids = cards.GetAll().Select(card => card.Id).ToHashSet();
        if (NpcMgr.Instance is { } npcs)
            foreach (var (id, data) in npcs.CardSystem.RegisteredData)
                if (npcs.GetById(id) == null) ids.ExceptWith(data.AllCardIds);
        return ids;
    }

    /// <summary>把各表读到本次操作的待恢复区，不登记实例、不执行出生或接入逻辑。</summary>
    public static void ReadAllTables(object manager, IReadOnlySet<int>? requiredIds = null)
    {
        if (current == null || writing) throw new InvalidOperationException("只能在读取世界时准备系统表。");
        foreach (var (name, table) in GetTables(manager))
            tables![table] = table.Read(manager.GetType().Name, name, requiredIds);
    }

    internal static void WriteTable<T>(string manager, string member, Dictionary<int, T> rows, IReadOnlySet<int>? ids)
    {
        var selected = ids == null ? rows :
            rows.Where(row => ids.Contains(row.Key)).ToDictionary(row => row.Key, row => row.Value);
        foreach (var (id, data) in selected)
            if (id <= 0 || data is null)
                throw new InvalidDataException($"存档表 {manager}.{member}[{id}] 编号无效或数据为空。");
        Write(manager, member, selected);
    }

    internal static IReadOnlyDictionary<int, T> Pending<T>(ISaveTable table)
    {
        if (tables == null || !tables.TryGetValue(table, out var rows) || rows == null)
            throw new InvalidOperationException($"本次读取尚未准备 {table.GetType().Name} 的数据。");
        return (IReadOnlyDictionary<int, T>)rows;
    }
}
