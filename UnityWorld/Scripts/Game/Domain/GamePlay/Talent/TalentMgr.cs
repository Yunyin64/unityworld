using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Save;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>单种禀赋的世界库存快照。未招募仙苗与实际持有者互斥占用。</summary>
    public sealed record TalentStock(TraitDefine Trait, int Total, int Available, int Pending, int Recruited, int Allocated);

    /// <summary>时代加赠的本期指定、实际投放、待选份数及历代在世份数。独立于天道库存。</summary>
    public sealed record TalentBonusStock(TraitDefine Trait, int Requested, int Allocated, int Pending, int Recruited);

    /// <summary>本世界的天道库存和十年仙苗名册。各势力和外部授予共用一份库存。</summary>
    public sealed partial class TalentMgr : IGameplayMgrBase
    {
        private TraitDefine[] entries = [];
        private TraitDefine[] personalities = [];
        private readonly HashSet<TraitDefine> bonusDefinitions = new();
        private readonly Dictionary<int, TalentCandidate> recruits = new();
        private EraTalentPool? current;
        private SaveModel.TalentRecord? pending;

        /// <summary>当前世界的唯一人才池。</summary>
        public static TalentMgr Instance { get; private set; }

        /// <summary>管理器名称。</summary>
        public string Name => nameof(TalentMgr);

        /// <summary>管理器职责。</summary>
        public string Desc => "天道库存、仙苗生成和招募";

        internal TalentMgr(int seed)
        {
            Instance = this;
            Seed = seed;
        }

        /// <summary>检查时代配额、先天库存和所有效果引用。</summary>
        public void Init()
        {
            var errors = new List<string>();
            var bonuses = new HashSet<TraitDefine>();
            foreach (var era in EraMgr.Instance.Definitions)
            {
                if (string.IsNullOrWhiteSpace(era.PoolId) || !TalentPoolDefineMgr.Instance.Contains(era.PoolId))
                    errors.Add($"时代 {era.DisplayName} 缺少有效小池 {era.PoolId}。");
                if (era.BonusTraits == null) errors.Add($"时代 {era.ID} 的 BonusTraits 需要填写对象。");
                foreach (var (id, count) in era.BonusTraits ?? [])
                {
                    if (string.IsNullOrWhiteSpace(id) || count <= 0)
                        errors.Add($"时代 {era.DisplayName} 的 BonusTraits 必须提供有效编号和正整数份数。");
                    else if (TraitDefineMgr.Instance.Get(id) is { } trait) bonuses.Add(trait);
                    else errors.Add($"时代 {era.DisplayName} 的加赠特质 {id} 不存在。");
                }
            }

            var definitions = TraitDefineMgr.Instance.GetAll().OrderBy(item => item.ID, StringComparer.Ordinal).ToArray();
            var stock = definitions.Where(item => item.WorldCount > 0).ToArray();
            var characters = definitions.Where(item => item.Type == nameof(Npc) && item.Category == "personality").ToArray();
            if (characters.Length == 0 || (stock.Length == 0 && bonuses.Count == 0))
                errors.Add("仙苗需要至少一种性格与一条可分配的禀赋。");

            var stats = new StatBlock();
            foreach (var entry in stock.Union(bonuses))
            {
                if (entry.DurationWeeks != -1 || entry.Category is "personality" or "practice_path" ||
                    !TraitMgr.Instance!.Validate(nameof(Npc), stats, entry) ||
                    entry.Cards.Any(id => CardDefineMgr.Instance.Get(id) == null))
                    errors.Add($"仙苗词条 {entry.ID} 的类别、期限或效果配置有误。");
            }
            if (errors.Count > 0) throw new InvalidDataException(string.Join(Environment.NewLine, errors));
            // 加载中途失败时不改动上次已发布的小池与加赠清单。
            entries = stock;
            personalities = characters;
            bonusDefinitions.Clear();
            bonusDefinitions.UnionWith(bonuses);
        }

        /// <summary>开局生成首榜，此后由时代管理器通知换榜。</summary>
        public void Begin()
        {
            // 开局才生成首榜。读档的名册已在 AfterLoad 装配，换代也只在正式过周时触发。
            if (!WorldMgr.IsSavingOrLoading) EnsureRoster();
            EraMgr.Instance.EraChanged += OnEraChanged;
        }

        private void OnEraChanged(int era) => EnsureRoster();

        /// <inheritdoc />
        public void Tick(float deltaTime) { }
        /// <inheritdoc />
        public void Update() { }
        /// <inheritdoc />
        public void Render(float dt) { }

        /// <summary>清理本世界的名册和时代监听。</summary>
        public void End()
        {
            EraMgr.Instance.EraChanged -= OnEraChanged;
            current = null;
            pending = null;
            recruits.Clear();
            Instance = null;
        }

        /// <summary>保留本期实际投放、候选次序和历代已招来源，不为保存而开榜。</summary>
        public IEnumerator Save()
        {
            var roster = current == null ? null : new SaveModel.RosterRecord(current.Era, EraMgr.Instance.Current.ID,
                PoolId, current.Allocated.ToDictionary(pair => pair.Key.ID, pair => pair.Value),
                current.BonusAllocated.ToDictionary(pair => pair.Key.ID, pair => pair.Value),
                current.Candidates.Select(person => person.Capture()).ToArray());
            var data = new SaveModel.TalentRecord(roster,
                recruits.ToDictionary(pair => pair.Key, pair => pair.Value.Capture()));
            SaveMgr.ValidateTalents(data);
            SaveMgr.Write(Name, "Roster", data);
            yield break;
        }

        /// <summary>先取回名册，等待本局角色和特质登记。</summary>
        public IEnumerator Load()
        {
            pending = SaveMgr.Read<SaveModel.TalentRecord>(Name, "Roster");
            yield break;
        }

        /// <summary>还原名册和已招关系。可用份额仍根据待选、实际持有和加赠来源查询。</summary>
        public void AfterLoad()
        {
            var data = pending!;
            SaveMgr.ValidateTalents(data);
            if (data.Roster is { } roster)
            {
                var definitions = TraitDefineMgr.Instance;
                current = new EraTalentPool(roster.Era,
                    roster.Allocated.ToDictionary(pair => definitions.Get(pair.Key), pair => pair.Value),
                    roster.BonusAllocated.ToDictionary(pair => definitions.Get(pair.Key), pair => pair.Value),
                    roster.Candidates.Select(person => new TalentCandidate(person)).ToList());
            }
            foreach (var (npcId, person) in data.Recruits)
                recruits.Add(npcId, new TalentCandidate(person));
            pending = null;
        }

        /// <summary>输出本代名册规模。</summary>
        public void Log() => LogMgr.Instance.Dbg("[TalentMgr] {0} 余 {1} 名仙苗", EraName, Candidates.Count);

        /// <summary>生成世界时使用的随机种子。</summary>
        public int Seed { get; }

        /// <summary>当前世界时代序号。</summary>
        public int Era => EraMgr.Instance.Era;

        /// <summary>当前灵潮的名称。</summary>
        public string EraName => EraMgr.Instance.Current.DisplayName;

        /// <summary>当前时代对应小池的生成特点。</summary>
        public string EraDescription => EraMgr.Instance.Current.Description;

        /// <summary>当前时代绑定的小池编号。</summary>
        public string PoolId => EraMgr.Instance.Current.PoolId;

        /// <summary>当前仍可招募的人选，顺序由该代种子决定。</summary>
        public IReadOnlyList<TalentCandidate> Candidates
        {
            get { return EnsureRoster().Candidates.AsReadOnly(); }
        }

        /// <summary>已入世且仍在本世界登记的同门。</summary>
        public IReadOnlyList<Npc> Recruits => recruits.Keys.Select(NpcMgr.Instance.GetById).ToArray();

        /// <summary>查询本名册招录的角色当年的先天面板。</summary>
        public TalentCandidate OriginOf(Npc npc) => recruits[npc.Id];

        internal void Forget(int id) => recruits.Remove(id);

        /// <summary>查询当前持有的这一份是否来自时代加赠。撤销后另行获得同一特质不继承来源。</summary>
        public bool IsBonus(Npc npc, TraitDefine trait) =>
            NpcMgr.Instance.TraitSystem.GetTrait(npc.Id, trait.ID)?.IsEraBonus == true;

        /// <summary>列出本期加赠和往期仍有人持有的加赠，未分配或已撤销的份额不进入大池。</summary>
        public IReadOnlyList<TalentBonusStock> BonusStock
        {
            get
            {
                var roster = EnsureRoster();
                var requested = EraMgr.Instance.Current.BonusTraits;
                return bonusDefinitions.OrderBy(t => t.ID, StringComparer.Ordinal).Select(trait =>
                    new TalentBonusStock(trait, requested.GetValueOrDefault(trait.ID),
                        roster.BonusAllocated.GetValueOrDefault(trait),
                        roster.Candidates.Count(person => person.BonusTraits.Contains(trait)),
                        NpcMgr.Instance.TraitSystem.CountHeld(trait.ID, true)))
                    .Where(item => item.Requested > 0 || item.Recruited > 0).ToArray();
            }
        }

        /// <summary>实时从仙苗和实际持有记录核算，撤销特质或注销人物后自动释放份额。</summary>
        public IReadOnlyList<TalentStock> Stock
        {
            get
            {
                var roster = EnsureRoster();
                var pendingCounts = roster.Candidates.SelectMany(person => person.PoolTraits)
                    .GroupBy(trait => trait).ToDictionary(group => group.Key, group => group.Count());
                return entries.Select(entry =>
                {
                    int total = entry.WorldCount;
                    int held = NpcMgr.Instance.TraitSystem.CountHeld(entry.ID, false);
                    int pending = pendingCounts.GetValueOrDefault(entry);
                    return new TalentStock(entry, total, total - held - pending, pending, held,
                        roster.Allocated.GetValueOrDefault(entry));
                }).ToArray();
            }
        }

        internal bool CanGrant(TraitDefine trait)
        {
            // 0 表示不受天道池限制。曾被某一时代加赠也不改变普通授予规则。
            if (trait.WorldCount == 0) return true;
            return NpcMgr.Instance.TraitSystem.CountHeld(trait.ID, false) + ReservedCount(trait.ID) < trait.WorldCount;
        }

        private int ReservedCount(string id)
        {
            // 过期的未招募份额一律归还。即使尚未再次打开名册也不占用库存。
            if (current == null || current.Era != Era) return 0;
            return current.Candidates.Count(person => person.PoolTraits.Any(item => item.ID == id));
        }

        private EraTalentPool EnsureRoster()
        {
            if (this != Instance) throw new InvalidOperationException("该世界的名册已关闭。");
            int target = Era;
            if (current != null && current.Era == target) return current;

            // 每代独立随机流；翻页、查看详情与战斗随机均不改变名单。
            var rng = new Rng(unchecked(Seed + target * 1_000_003));
            var settings = EraMgr.Instance.Current;
            // 全部拼装成功后才替换名册，异常不会留下半张榜。
            current = Generate(target, settings, TalentPoolDefineMgr.Instance.Get(settings.PoolId), rng);
            return current;
        }

        /// <summary>确认时释放此人的预留份额，由正式出生流程接管。失败回到原榜位。</summary>
        public Npc? Recruit(TalentCandidate candidate)
        {
            if (this != Instance) return null;
            var candidates = EnsureRoster().Candidates;
            int index = candidates.IndexOf(candidate);
            if (index < 0) return null;
            var context = new BirthContext { Applicant = candidate };
            // 入世时要释放本人预占的名额。没有落点或出生流程中断，都按原顺序恢复。
            candidates.RemoveAt(index);
            bool recruited = false;
            try
            {
                var npc = PlaneMgr.Instance.MainPlane.Spawn(context);
                if (npc == null) return null;
                recruits.Add(npc.Id, candidate);
                recruited = true;
                return npc;
            }
            finally
            {
                if (!recruited) candidates.Insert(index, candidate);
            }
        }
    }
}
