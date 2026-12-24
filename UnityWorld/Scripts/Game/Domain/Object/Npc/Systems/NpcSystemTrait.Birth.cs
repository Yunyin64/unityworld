using System.Text.Json;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public partial class NpcSystemTrait
    {
        private Dictionary<string, int> initialTraitCounts = new(StringComparer.OrdinalIgnoreCase);

        internal void LoadInitialTraitCounts(JsonElement settings) =>
            initialTraitCounts = settings.EnumerateArray().ToDictionary(
                entry => entry.GetProperty("Category").GetString()!,
                entry => entry.GetProperty("Count").GetInt32(), StringComparer.OrdinalIgnoreCase);

        /// <summary>出生时登记持有数据，并按创建上下文授予初始 Trait。</summary>
        public override void OnEntityBorn(BirthContext context)
        {
            var npc = context.MainNpc;
            var data = new NpcTraitData();
            Register(npc, data);
            var definitions = Traits.Definitions.Where(define => define.Type == nameof(Npc))
                .OrderBy(define => define.ID, StringComparer.Ordinal).ToArray();
            var selected = new List<TraitDefine>();
            foreach (string id in context.Get<string[]>("InitTraits") ?? [])
            {
                var define = Find(id)!;
                if (selected.Contains(define)) continue;
                selected.Add(define);
                if (define.Inheritance != null && context.FirstParent == null && context.SecondParent == null)
                {
                    data.InheritedCopies.Add(define.ID, 2);
                    data.ExpressedInheritance.Add(define.ID);
                }
            }

            foreach (var define in definitions)
            {
                if (define.Inheritance is not { } inheritance) continue;
                bool Transmit(Npc? parent)
                {
                    if (parent == null || GetInheritedCopies(parent.Id, define.ID) == 0) return false;
                    float chance = GetData(parent.Id).ExpressedInheritance.Contains(define.ID)
                        ? inheritance.ExpressedChance : inheritance.CarrierChance;
                    return chance >= 1 || chance > 0 && npc.Soul.Random(0f, 1f) < chance;
                }

                int copies = (Transmit(context.FirstParent) ? 1 : 0) + (Transmit(context.SecondParent) ? 1 : 0);
                if (copies > 0) data.InheritedCopies.Add(define.ID, copies);
                if (copies < 2 || selected.Any(item => TraitMgr.Conflicts(item, define))) continue;
                data.ExpressedInheritance.Add(define.ID);
                if (!selected.Contains(define)) selected.Add(define);
            }

            var slots = new List<string>();
            // 手工装配的角色按预设 Trait 生成。普通 NPC 才从全局配额补抽。
            var quotas = context.AssemblySource == NpcAssemblySource.Generated ? initialTraitCounts : [];
            foreach (var (category, quantity) in quotas.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                int missing = quantity - selected.Count(item => Same(item.Category, category));
                slots.AddRange(Enumerable.Repeat(category, missing));
            }

            // 有冲突时回溯，避免一项随机结果耗尽其他类别的合法候选。
            bool Fill(int index)
            {
                if (index == slots.Count) return true;
                var options = definitions.Where(define => Same(define.Category, slots[index]) &&
                    !selected.Contains(define) && !selected.Any(item => TraitMgr.Conflicts(item, define))).ToList();
                while (options.Count > 0)
                {
                    int choice = npc.Soul.Random(0, options.Count);
                    var define = options[choice];
                    options.RemoveAt(choice);
                    selected.Add(define);
                    if (Fill(index + 1)) return true;
                    selected.RemoveAt(selected.Count - 1);
                }
                return false;
            }
            if (!Fill(0))
                throw new InvalidOperationException($"初始 Trait 没有满足分类配额的合法组合：{string.Join(", ", slots.Distinct())}。");

            foreach (var define in selected)
                if (!AddTrait(npc, define.ID, context.Applicant?.BonusTraits.Contains(define) == true))
                    throw new InvalidOperationException($"无法授予初始 Trait {define.ID}。");
        }
    }
}
