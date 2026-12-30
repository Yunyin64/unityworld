using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public partial class StageNpc
    {
        /// <summary>按父卡编号索引的装备快照</summary>
        private readonly Dictionary<int, Equip> equipmentSnapshots = new();
        /// <summary>按编号索引的装备来源父卡</summary>
        private readonly Dictionary<int, Card> equipmentSources = new();
        /// <summary>局内装备属性的临时修正</summary>
        private readonly List<(int EquipmentId, string Stat, float Delta, int LastRound)> equipmentChanges = new();

        /// <summary>按编号查本场卡牌或快照中的装备父卡</summary>
        internal Card FindStageCard(int id) => CardData.AllCards.FirstOrDefault(card => card.Id == id)
            ?? equipmentSources.GetValueOrDefault(id);

        /// <summary>从世界卡复制本场可用的装备和父卡数据</summary>
        private void SnapshotEquipment(Npc worldNpc)
        {
            // 已装备的父卡可以不在场上或候补；保留其数据而不额外创建场上卡。
            var selected = CardData.AllCards.ToDictionary(card => card.Id);
            foreach (var card in worldNpc.GetAllCards())
            {
                if (!selected.ContainsKey(card.Id) && !CardData.EquippedFaBao.Contains(card.Id)) continue;
                if (card.GetEquip() is not { } equip) continue;
                equipmentSnapshots.Add(card.Id, equip.Snapshot());
                equipmentSources.Add(card.Id, selected.GetValueOrDefault(card.Id) ?? card.CreateDataSnapshot());
            }
        }

        internal IEnumerable<int> EquipmentIds => equipmentSnapshots.Keys;

        /// <summary>获取本卡实际绑定的装备编号。多个招式可指向同一装备。</summary>
        public int? GetStageEquipmentId(StageCard card)
        {
            int id = card.IsZhaoShi ? card.ParentCardId : card.Id;
            return equipmentSnapshots.ContainsKey(id) ? id : null;
        }

        /// <summary>只读装备数据。含动态攻击光环时不可再次调用脚本，不用底值冒充最终攻击。</summary>
        public StageEquipmentValue ReadPresentationEquipment(int id)
        {
            if (!equipmentSnapshots.ContainsKey(id) || Scene?.HasStatHook("OnModifierStatEquipmentAttack") == true) return null;
            var equip = ReadStageEquipment(id, includeAura: false);
            return new(equip.Attack, equip.Defend, equip.Speed);
        }

        /// <summary>复制指定装备并计算尚未过期的属性修正</summary>
        internal Equip ReadStageEquipment(int id, bool includeAura = true)
        {
            if (!equipmentSnapshots.TryGetValue(id, out var original)) return null;
            var result = original.Snapshot();
            double attack = original.Attack;
            double defense = original.Defend;
            double speed = original.Speed;
            foreach (var change in equipmentChanges)
            {
                if (change.EquipmentId != id || change.LastRound < Backpack.Round) continue;
                switch (change.Stat)
                {
                    case "Attack": attack += change.Delta; break;
                    case "Defend": defense += change.Delta; break;
                    case "Speed": speed += change.Delta; break;
                }
            }

            // 招式与装备本身都按同一个父卡 ID 读取。光环只查原定义和当前选区，避免递归读取最终攻击。
            if (includeAura && Scene != null && EquipDefineMgr.Instance?.Get(original.DefineId) is { } definition)
            {
                var query = new ContextBase();
                query.Set("Owner", this);
                query.Set("ParentCardId", id);
                query.Set("EquipmentDefine", definition);
                attack += Scene.CollectModifierStat(query, "EquipmentAttack");
            }
            result.Attack = (int)Math.Clamp(attack, 0, int.MaxValue);
            result.Defend = (int)Math.Clamp(defense, 0, int.MaxValue);
            result.Speed = (float)Math.Clamp(speed, 0, float.MaxValue);
            return result;
        }

        /// <summary>给直接装备或招式绑定装备添加限时属性修正</summary>
        internal void ChangeEquipmentStat(StageCard target, string stat, float delta, int rounds)
        {
            if (!float.IsFinite(delta) || delta == 0 || rounds < 0 ||
                stat is not ("Attack" or "Defend" or "Speed") ||
                (stat != "Speed" && delta != MathF.Truncate(delta))) return;

            if (GetStageEquipmentId(target) is not int id) return;
            equipmentChanges.Add((id, stat, delta, GetLastEffectRound(rounds)));
            Scene.RecordEquipment(this, applied: true);
        }
    }
}
