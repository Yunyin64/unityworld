using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Save;

public static partial class SaveMgr
{
    internal static void ValidateTalents(SaveModel.TalentRecord data)
    {
        if (data.Recruits == null) throw new InvalidDataException("TalentMgr 缺少已招仙苗来源。");
        // 尚未开过榜和本期已经招空含义不同。后者必须留有本期投放记录和空候选列表。
        if (data.Roster == null)
        {
            if (data.Recruits.Count != 0) throw new InvalidDataException("TalentMgr 已有招募记录却缺少名册。");
            return;
        }
        var roster = data.Roster;
        var era = EraMgr.Instance;
        if (roster.Era != era.Era || roster.EraId != era.Current.ID || roster.PoolId != era.Current.PoolId ||
            roster.Allocated == null || roster.BonusAllocated == null || roster.Candidates == null)
            throw new InvalidDataException($"TalentMgr 第 {roster.Era} 代名册与当前时代、人才池或投放记录不符。");

        var identities = new HashSet<(int Era, int Id)>();
        var reserved = new Dictionary<string, int>();
        var allocated = new Dictionary<string, int>();
        var bonuses = new Dictionary<string, int>();
        void CheckPerson(SaveModel.CandidateRecord person, bool recruited)
        {
            if (person == null) throw new InvalidDataException("TalentMgr 仙苗资料为空。");
            string path = $"TalentMgr 第 {person.Era} 代仙苗 {person.Id}";
            if (person.Era < 1 || person.Era > roster.Era || !recruited && person.Era != roster.Era ||
                person.Id <= 0 || !identities.Add((person.Era, person.Id)))
                throw new InvalidDataException($"{path} 身份重复或代次无效。");
            if (person.SoulSeed <= 0 || !Enum.IsDefined(person.Gender) || person.Surname == null ||
                person.GivenName == null || person.DaoTitle == null || person.Appearance?.Parts == null ||
                person.BaseStats == null || person.Stats == null || !person.BaseStats.Keys.ToHashSet().SetEquals(person.Stats.Keys) ||
                person.Traits == null || person.BonusCount < 0 || person.BonusCount >= person.Traits.Length ||
                person.Traits.Distinct().Count() != person.Traits.Length)
                throw new InvalidDataException($"{path} 身份、属性或禀赋记录不完整。");
            for (int i = 0; i < person.Traits.Length; i++)
            {
                string key = person.Traits[i];
                if (string.IsNullOrWhiteSpace(key) || TraitDefineMgr.Instance.Get(key) is not { } trait ||
                    trait.Type != nameof(Npc) || (i == 0) != (trait.Category == "personality"))
                    throw new InvalidDataException($"{path} 的禀赋「{key}」缺失或类别不符。");
                if (i == 0 || person.Era != roster.Era) continue;
                bool bonus = i >= person.Traits.Length - person.BonusCount;
                var counts = bonus ? bonuses : allocated;
                counts[key] = counts.GetValueOrDefault(key) + 1;
                if (!recruited && !bonus) reserved[key] = reserved.GetValueOrDefault(key) + 1;
            }
        }

        foreach (var candidate in roster.Candidates) CheckPerson(candidate, false);
        foreach (var (npcId, origin) in data.Recruits)
        {
            if (NpcMgr.Instance.GetById(npcId) == null)
                throw new InvalidDataException($"TalentMgr 已招来源缺少修士 {npcId}。");
            CheckPerson(origin, true);
        }

        // 已离世者会解除来源，实际投放量可以大于当前仍有记录的人数。
        foreach (var key in roster.Allocated.Keys.Union(allocated.Keys))
        {
            var trait = TraitDefineMgr.Instance.Get(key);
            if (trait == null || !roster.Allocated.TryGetValue(key, out int count) ||
                count < allocated.GetValueOrDefault(key) || count > trait.WorldCount ||
                reserved.GetValueOrDefault(key) + NpcMgr.Instance.TraitSystem.CountHeld(key, false) > trait.WorldCount)
                throw new InvalidDataException($"TalentMgr 禀赋「{key}」的投放、持有或预留份额不符。");
        }
        foreach (var key in era.Current.BonusTraits.Keys.Union(roster.BonusAllocated.Keys).Union(bonuses.Keys))
            if (!era.Current.BonusTraits.TryGetValue(key, out int requested) ||
                !roster.BonusAllocated.TryGetValue(key, out int count) ||
                count < bonuses.GetValueOrDefault(key) || count > requested)
                throw new InvalidDataException($"TalentMgr 加赠禀赋「{key}」的投放份额不符。");
    }
}
