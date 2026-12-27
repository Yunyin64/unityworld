using System.Text.Json;
using System.Text.Json.Nodes;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Save;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

public static partial class WorldSaveTests
{
    private static void PrepareEraFixture(string dataRoot)
    {
        // 只改本轮临时目录的首代配置，使两次读档都能检查加赠库存。
        string file = Path.Combine(dataRoot, "Era", "Eras.json");
        var eras = JsonNode.Parse(File.ReadAllText(file)).AsArray();
        var first = eras.Single(row => row["Order"].GetValue<int>() == 1);
        first["BonusTraits"] = new JsonObject { ["body_forge"] = 5, ["gift_shovel"] = 10 };
        File.WriteAllText(file, eras.ToJsonString());
    }

    private static (Action Verify, Action AdvanceEra) PrepareTalentRoster()
    {
        static string Original(TalentCandidate candidate) => JsonSerializer.Serialize(candidate.Capture(), SaveJson.Options);
        static (string, int, int, int, int)[] Stock(TalentMgr mgr) => mgr.Stock.Select(item =>
            (item.Trait.ID, item.Available, item.Pending, item.Recruited, item.Allocated)).ToArray();
        static (string, int, int, int, int)[] Bonuses(TalentMgr mgr) => mgr.BonusStock.Select(item =>
            (item.Trait.ID, item.Requested, item.Allocated, item.Pending, item.Recruited)).ToArray();

        var mgr = TalentMgr.Instance;
        var selected = mgr.Candidates.First(candidate => candidate.BonusTraits.Count > 0);
        var npc = mgr.Recruit(selected);
        Check(npc != null, "本期招募一名带时代加赠的仙苗");
        NpcMgr.Instance.BioSystem.GetData(npc.Id).NameData.GivenName = "入世后改名";
        var before = mgr.Candidates.Select(Original).ToArray();
        var original = Original(selected);
        var stock = Stock(mgr);
        var bonus = Bonuses(mgr);
        int era = mgr.Era;

        void Verify()
        {
            var restored = TalentMgr.Instance;
            var actor = NpcMgr.Instance.GetById(npc.Id);
            var origin = restored.OriginOf(actor);
            Check(restored.Era == era && restored.Candidates.Select(Original).SequenceEqual(before) &&
                !restored.Candidates.Any(candidate => candidate.Id == selected.Id),
                "同一期的待选顺序、名字、外观、禀赋及两套属性不重抽，已招者不回榜");
            Check(restored.Recruits.Single() == actor && actor.GetName() != origin.Name &&
                Original(origin) == original && origin.BonusTraits.All(trait => restored.IsBonus(actor, trait)) &&
                restored.Recruit(origin) == null, "已招来源使用入世前的资料，不能重复招募");
            Check(Stock(restored).SequenceEqual(stock) && Bonuses(restored).SequenceEqual(bonus),
                "实际投放、待选、已招、可用及加赠库存均与存前相同");
        }

        void AdvanceEra()
        {
            var manager = EraMgr.Instance;
            var pool = TalentMgr.Instance;
            var stale = pool.Candidates.First();
            var changes = new List<int>();
            TalentCandidate first = null;
            void Changed(int number)
            {
                changes.Add(number);
                first = pool.Candidates.First();
            }
            manager.EraChanged += Changed;
            try
            {
                while (manager.WeeksUntilNextEra > 1) WorldTime.AdvanceWeek();
                Check(changes.Count == 0 && pool.Candidates.First() == stale, "未到换代周不重开名册");
                WorldMgr.AdvanceWeek();
                Check(changes.SequenceEqual([era + 1]) && first != stale && pool.Candidates.First() == first &&
                    pool.Candidates.Count == TalentPoolDefineMgr.Instance.Get(pool.PoolId).Population &&
                    pool.Recruit(stale) == null && Original(pool.OriginOf(pool.Recruits.Single())) == original,
                    "正式换代只开一次新榜，新旧榜的同号仙苗各有身份，历代已招来源仍在");
            }
            finally { manager.EraChanged -= Changed; }
        }
        return (Verify, AdvanceEra);
    }
}
