using System.Globalization;
using System.Text.Json;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Save;

public static partial class SaveMgr
{
    internal const string CardRecords = "Cards";

    // 角色、物品、功法等都要核对同一份卡号，仅读取一次，操作结束即释放。
    [ThreadStatic] private static Dictionary<int, SaveModel.CardRecord>? cardIndex;
    private static Dictionary<int, SaveModel.CardRecord> CardIndex =>
        cardIndex ??= ReadTable<SaveModel.CardRecord>(nameof(CardMgr), CardRecords);

    private static void ValidateHeader(SaveModel? model, string slot)
    {
        if (model?.World == null || model.Managers == null)
            throw new InvalidDataException($"存档「{slot}」缺少世界或管理器记录。");
        foreach (var (name, records) in model.Managers)
            if (records == null) throw new InvalidDataException($"存档「{slot}」缺少 {name} 的记录。");
        if (model.World.LastPlaneId is < 1 or int.MaxValue || model.World.IssuedIds == null)
            throw new InvalidDataException($"存档「{slot}」缺少有效的位面计数或已发编号。");
        var ids = new HashSet<int>();
        foreach (int id in model.World.IssuedIds)
            if (id is < 10_000_000 or >= 100_000_000 || !ids.Add(id))
                throw new InvalidDataException($"存档「{slot}」已发实例编号 {id} 越界或重复。");
        if (model.World.PlayerSectId <= 0)
            throw new InvalidDataException($"存档「{slot}」玩家组织编号 {model.World.PlayerSectId} 无效。");
        if (model.World.ActiveNpcId is <= 0 || model.World.TrainId is <= 0 ||
            model.World.TrainId != null && model.World.ActiveNpcId == null)
            throw new InvalidDataException($"存档「{slot}」当前修士 {model.World.ActiveNpcId} 与培养 {model.World.TrainId} 的绑定无效。");
        if (model.World.ElapsedWeeks < 0 || model.World.CurrentTick < 0 ||
            !float.IsFinite(model.World.DeltaTime) || !float.IsFinite(model.World.TotalTime) ||
            model.World.DeltaTime < 0 || model.World.TotalTime < 0)
            throw new InvalidDataException($"存档「{slot}」世界周数或物理时钟无效。");
    }

    // 保存时和读档接回 NPC 后使用同一份名册检查。当前没有打开培养也必须有玩家组织。
    internal static void ValidateSects(SectMgr sects)
    {
        var world = current!.World;
        var player = sects.GetById(world.PlayerSectId)
            ?? throw new InvalidDataException($"找不到玩家组织 {world.PlayerSectId}。");
        if (world.ActiveNpcId is int npcId && !player.HasMember(npcId))
            throw new InvalidDataException($"当前修士 {npcId} 不属于玩家组织 {player.Id}。");

        var issued = world.IssuedIds.ToHashSet();
        foreach (var sect in sects.GetAll())
        {
            if (!issued.Contains(sect.Id) || NpcMgr.Instance.GetById(sect.Id) != null || CardMgr.Instance.GetById(sect.Id) != null)
                throw new InvalidDataException($"组织 {sect.Id} 未发号或与修士、卡牌编号冲突。");
            RequireDefinition(SectDefineMgr.Instance.Get(sect.DefineId), sect.Id, sect.DefineId);
            if (sect.CreatedWeek < 0 || sect.CreatedWeek > world.ElapsedWeeks ||
                sect.FoundedWeek is long founded && (founded < sect.CreatedWeek || founded > world.ElapsedWeeks))
                throw new InvalidDataException($"组织 {sect.Id} 创建周 {sect.CreatedWeek} 或建宗周 {sect.FoundedWeek} 无效。");

            var members = new HashSet<int>();
            foreach (int id in sects.MemberSystem.GetData(sect.Id).Members)
                if (!members.Add(id) || NpcMgr.Instance.GetById(id) == null)
                    throw new InvalidDataException($"组织 {sect.Id} 中的修士 {id} 重复或不存在。");
        }
    }

    // JsonSerializer 读字典时会让后一个同名键覆盖前一个，必须先检查原文件。
    private static void CheckUniqueKeys(JsonElement data, string path)
    {
        if (data.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in data.EnumerateObject())
            {
                if (!names.Add(item.Name))
                    throw new InvalidDataException($"存档 {path} 存在重复编号或字段「{item.Name}」。");
                if (item.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
                    CheckUniqueKeys(item.Value, $"{path}.{item.Name}");
            }
        }
        else if (data.ValueKind == JsonValueKind.Array)
        {
            int index = 0;
            foreach (var item in data.EnumerateArray())
            {
                if (item.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
                    CheckUniqueKeys(item, $"{path}[{index}]");
                index++;
            }
        }
    }

    internal static Dictionary<int, T> ReadTable<T>(string manager, string member, IReadOnlySet<int>? requiredIds = null)
    {
        var data = RequireRecord(manager, member);
        if (data.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"存档表 {manager}.{member} 必须按实例编号索引。");
        var rows = new Dictionary<int, T>();
        foreach (var row in data.EnumerateObject())
        {
            string key = row.Name;
            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id <= 0)
                throw new InvalidDataException($"存档表 {manager}.{member} 的实例编号「{key}」无效。");
            if (row.Value.ValueKind == JsonValueKind.Null)
                throw new InvalidDataException($"存档表 {manager}.{member}[{id}] 缺少数据。");
            if (!rows.TryAdd(id, Decode<T>(manager, $"{member}[{id}]", row.Value)))
                throw new InvalidDataException($"存档表 {manager}.{member} 的实例编号 {id} 重复。");
        }
        if (requiredIds != null) RequireRows(requiredIds, rows, $"{manager}.{member}");
        return rows;
    }

    // 按同一份文件的身份记录校验，不能用当前局的 CardMgr.GetById 猜测读档结果。
    // 保存时等所有管理器交完表，读取时在任何管理器接入实例之前完成。
    private static void ValidateCardReferences()
    {
        // 管理器的灵魂记录独立于对象表。持卡、卡身份和基础表中任何一项出现都要核对卡号。
        bool hasNpcs = current!.Managers.TryGetValue(nameof(NpcMgr), out var npcs) &&
            npcs.ContainsKey(nameof(NpcMgr.CardSystem));
        if (!hasNpcs && (!current.Managers.TryGetValue(nameof(CardMgr), out var records) ||
            !records.ContainsKey(CardRecords) && !records.ContainsKey(nameof(CardMgr.DataSystem)))) return;
        var cards = CardIndex;
        foreach (var (id, card) in cards)
        {
            if (string.IsNullOrWhiteSpace(card.DefineId) || !CardDefineMgr.Instance.Contains(card.DefineId))
                throw new InvalidDataException($"CardMgr.{CardRecords}[{id}] 缺少卡牌定义「{card.DefineId}」。");
            if (!cards.ContainsKey(card.ParentCardId))
                throw new InvalidDataException($"CardMgr.{CardRecords}[{id}] 的父卡 {card.ParentCardId} 不存在。");
        }
        if (!hasNpcs) return;

        var owners = new Dictionary<int, int>();
        foreach (var (npcId, data) in ReadTable<NpcCardData>(nameof(NpcMgr), nameof(NpcMgr.CardSystem)))
        {
            string path = $"{nameof(NpcMgr)}.{nameof(NpcMgr.CardSystem)}[{npcId}]";
            if (data.AllCardIds == null || data.Field == null || data.Reserve == null || data.EquippedFaBao == null)
                throw new InvalidDataException($"{path} 缺少持卡或分组列表。");
            foreach (int id in data.AllCardIds)
            {
                if (!cards.ContainsKey(id))
                    throw new InvalidDataException($"{path}.AllCardIds 引用了不存在的卡 {id}。");
                if (!owners.TryAdd(id, npcId))
                    throw new InvalidDataException($"{path} 重复持有卡 {id}，已登记给角色 {owners[id]}。");
            }
            foreach (int id in data.Field.Concat(data.Reserve).Concat(data.EquippedFaBao))
                if (owners.GetValueOrDefault(id) != npcId)
                    throw new InvalidDataException($"{path} 的分组引用了未持有的卡 {id}。");
            if (data.MainGongFaCardId is int main && owners.GetValueOrDefault(main) != npcId)
                throw new InvalidDataException($"{path}.MainGongFaCardId 引用了未持有的卡 {main}。");
        }
    }
}
