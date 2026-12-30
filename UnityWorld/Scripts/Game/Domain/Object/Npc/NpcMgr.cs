using System.Collections;
using UnityWorld.Game.Data;
using UnityWorld.Core;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// NPC管理器：负责NPC的创建、查找、销毁，以及驱动所有NPC子系统Tick
    /// </summary>
    public class NpcMgr: DomainMgrBase<Npc>, ISoulBase
    {
        /// <summary>当前角色管理器</summary>
        public static NpcMgr Instance { get; private set; }
        private readonly List<Npc> restoring = [];
        private Dictionary<int, NpcTraitData> pendingTraits = [];

        // ── 子系统 ────────────────────────────────────────
        /// <summary>角色生理系统</summary>
        public NpcSystemBio BioSystem { get; } = new();
        /// <summary>年龄、余寿和伤损。</summary>
        public NpcSystemHealth HealthSystem { get; } = new();
        /// <summary>角色基础外观及显示外观。</summary>
        public NpcSystemAppearance AppearanceSystem { get; } = new();
        /// <summary>角色修行系统</summary>
        public NpcSystemCultivation CultivationSystem { get; } = new();
        /// <summary>角色持卡系统</summary>
        public NpcSystemCard CardSystem { get; } = new();
        /// <summary>角色物品栏系统。</summary>
        [SaveTable(SaveTableMode.Derived)]
        public NpcSystemInventory InventorySystem { get; } = new();
        /// <summary>角色备战背包系统</summary>
        public NpcSystemBackpack BackpackSystem { get; } = new();
        /// <summary>角色位置系统</summary>
        public NpcSystemPosition PositionSystem { get; } = new();
        /// <summary>角色行为系统</summary>
        public NpcSystemBehavior BehaviorSystem { get; } = new();
        /// <summary>角色的个人故事池与当前、待处理故事。</summary>
        [SaveTable(SaveTableMode.Manual)]
        public NpcSystemStory StorySystem { get; } = new();
        /// <summary>角色特质系统</summary>
        [SaveTable(SaveTableMode.Manual)]
        public NpcSystemTrait   TraitSystem { get; } = new();
        /// <summary>角色性格系统</summary>
        public NpcSystemPersonality   PersonalitySystem { get; } = new();


        /// <summary>以种子初始化基础实体数据并登记管理器</summary>
        public NpcMgr(int seed = 12345)
        {
            Soul = new SoulData(seed);
            Instance = this;
        }

        /// <summary>管理器的基础实体数据</summary>
        public SoulData Soul {get;set;}

        // ── Tick ─────────────────────────────────────────


        /// <summary>
        /// 驱动所有NPC的所有子系统Tick（按优先级顺序）
        /// </summary>
        public override void Tick(float deltaTime)
        {
            foreach (var npc in _allEntities.Values)
            {
                if (TrainMgr.Instance.GetByNpcId(npc.Id) != null) continue;
                BioSystem.OnTick(npc, deltaTime);
                PositionSystem.OnTick(npc, deltaTime);
                TraitSystem.OnTick(npc, deltaTime);
                CardSystem.OnTick(npc, deltaTime);
                InventorySystem.OnTick(npc, deltaTime);
                BackpackSystem.OnTick(npc, deltaTime);
                CultivationSystem.OnTick(npc, deltaTime);
                BehaviorSystem.OnTick(npc, deltaTime);

            }
        }
        /// <summary>初始化全局持卡配置与普通 NPC 共用的 Trait 生成规则。</summary>
        public override void Init()
        {
            CardSystem.LoadInitialCardIds(GlobalSettingMgr.Instance!.GetList("InitialCardIds"));
            TraitSystem.LoadInitialTraitCounts(GlobalSettingMgr.Instance!.GetList("InitialTraitCounts"));
        }

        /// <summary>保留世界启动回调</summary>
        public override void Begin()
        {
            
        }

        /// <summary>保留帧更新回调</summary>
        public override void Update()
        {
            
        }

        /// <summary>保留渲染回调</summary>
        public override void Render(float dt)
        {
            
        }

        /// <summary>注销全部角色，同时清理未入世角色的位置、行为、叙事和背包数据。</summary>
        public override void End()
        {
            // 包括失败创建和未落地对象；新世界不继承旧位置或周移动。
            foreach (var id in _allEntities.Keys.ToArray()) RemoveCore(id);
            restoring.Clear();
            pendingTraits.Clear();
            PositionSystem.Clear(); BehaviorSystem.Clear();
            StorySystem.Clear();
            HealthSystem.Clear();
            BackpackSystem.Clear();
            if (ReferenceEquals(Instance, this)) Instance = null;
        }

        /// <summary>只收集已正式接入的角色，按原号保存灵魂、独立系统和标准系统表。</summary>
        public override IEnumerator Save()
        {
            SaveMgr.Write(nameof(NpcMgr), nameof(Soul), Soul);
            var souls = GetAll().ToDictionary(npc => npc.Id, npc => npc.Soul);
            SaveMgr.Write(nameof(NpcMgr), "Souls", souls);
            var ids = souls.Keys.ToArray();
            SaveMgr.Write(nameof(NpcMgr), "Stats", ids.ToDictionary(id => id, id => GetById(id).Stats.SaveEntries()));
            foreach (int id in ids)
                SaveMgr.ValidateBehavior(id, PositionSystem.GetData(id), BehaviorSystem.GetData(id));
            StorySystem.Save(ids);
            SaveMgr.Write(nameof(NpcMgr), nameof(TraitSystem), ids.ToDictionary(id => id, TraitSystem.GetData));
            SaveMgr.WriteAllTables(this);
            yield break;
        }

        /// <summary>先取回独立数据和每个角色的唯一属性块，不运行出生、模板试装或特质发放。</summary>
        public override IEnumerator Load()
        {
            Soul = SaveMgr.Read<SoulData>(nameof(NpcMgr), nameof(Soul));
            var souls = SaveMgr.ReadNpcSouls();
            var ids = souls.Keys.ToHashSet();
            var stats = SaveMgr.ReadStats(nameof(NpcMgr), ids);
            SaveMgr.ReadAllTables(this, ids);
            StorySystem.Load(ids);
            pendingTraits = SaveMgr.ReadTable<NpcTraitData>(nameof(NpcMgr), nameof(TraitSystem), ids);
            foreach (var (id, soul) in souls)
            {
                var npc = new Npc(soul);
                restoring.Add(npc);
                npc.Stats.RestoreEntries(stats[id]);
                BioSystem.Register(npc, BioSystem.PendingData[id]);
                AppearanceSystem.Register(npc, AppearanceSystem.PendingData[id]);
                PersonalitySystem.Register(npc, PersonalitySystem.PendingData[id]);
                CultivationSystem.Register(npc, CultivationSystem.PendingData[id]);
                HealthSystem.Register(npc, HealthSystem.PendingData[id]);
                StorySystem.RestorePools(npc);
            }
            yield break;
        }

        /// <summary>所有基础记录齐备后，按原号接回每位修士，不重新占用出生时的招募份额。</summary>
        public override void AfterLoad()
        {
            SaveMgr.ValidatePositions(PositionSystem.PendingData);
            foreach (var npc in restoring)
            {
                int id = npc.Id;
                var cards = CardSystem.PendingData[id];
                var layout = BackpackSystem.PendingData[id];
                cards.AllCards = cards.AllCardIds.Select(CardMgr.Instance.GetById).ToList();
                SaveMgr.RestorePlacements(npc, cards, layout, CultivationSystem.GetData(id));
                // 只提交已确定的摆位。重新走编辑流程会补招式、移动伤势或重选道途。
                BackpackSystem.Commit(npc, cards, layout);
                InventorySystem.Register(npc, new NpcInventoryData { NpcId = id });
                SaveMgr.ValidateTraits(nameof(Npc), id, npc.Stats, pendingTraits[id].Traits);
                SaveMgr.ValidateGrants(id, cards, pendingTraits[id]);
                TraitSystem.Register(npc, pendingTraits[id]);
                // 只恢复属性贡献，不能用 NpcSystemTrait.ReapplyAll 补发一张已经存在的卡。
                TraitMgr.Instance.ReapplyAll(nameof(Npc), id);
                var position = PositionSystem.PendingData[id];
                PositionSystem.Restore(npc, position);
                BehaviorSystem.Restore(npc, position);
                base.Add(id, npc);
            }
            restoring.Clear();
            pendingTraits.Clear();
        }

        /// <summary>
        /// 从 NpcDefine 模板直接组装 NPC（无因果，不走 Birth/GlyphMgr）。
        /// 候选配装通过校验后才提交。配装不合法时返回 null。
        /// </summary>
        public Npc Assemble(NpcDefine define, Dictionary<string, string>? appearance = null)
            => AssembleTemplate(define, appearance, register: false);

        /// <summary>指定人物按模板原有身份入世，落点由创世流程安排。</summary>
        internal Npc BirthFixed(NpcDefine define) => AssembleTemplate(define, null, register: true);

        private Npc AssembleTemplate(NpcDefine define, Dictionary<string, string>? appearance, bool register)
        {
            // 仅创世允许完全空的配装。已指定的功法、装备和摆位仍按试战模板完整校验。
            bool empty = define.IsEmptyLoadout;
            if (empty && !register) return null;
            var templateSpace = empty ? new NpcBackpackData() : ResolveTemplateSpace(define,
                CultivationDefineMgr.Instance.Get(define.MainGongFaId), CardDefineMgr.Instance.Get, ShapeDefineMgr.Instance.Get);
            var ctx = NpcDefineMgr.ToBirthContext(define);
            // 试战的冻结选择只覆盖本次装配，无需改写正式模板。
            if (appearance != null) ctx.Set("Appearance", appearance);
            ctx.AssemblySource = NpcAssemblySource.Template;
            var npc = ctx.MainNpc = new Npc(Soul.NewId());
            var candidateCards = new NpcCardData();
            using var assembly = new NpcAssembly(this, npc, candidateCards);
            InitializeSystems(ctx);
            if (!empty) AssembleTemplateBackpack(npc, define, candidateCards, templateSpace);
            TraitSystem.OnEntityBorn(ctx);
            if (!empty && !CultivationSystem.SyncPracticePath(npc, templateSpace.Path)) return null;

            // 初始持卡和特质授卡只加入持有列表，不改变模板的初始位置与上场顺序。
            foreach (var card in CardSystem.GetData(npc.Id).AllCards)
                CardSystem.GainCard(candidateCards, card);
            if (!ValidationMgr.Instance!.Backpack.ValidateLoadout(npc, templateSpace, candidateCards, allowEmpty: empty).Success)
                return null;

            candidateCards.EquippedFaBao = NpcSystemBackpack.ResolveEquipment(templateSpace, candidateCards);
            BackpackSystem.Commit(npc, candidateCards, templateSpace);
            if (register) base.Add(npc.Id, npc);
            return assembly.Complete();
        }

        /// <summary>按玩家或生成来源装配临时角色。模板必须从 Assemble 入口装配。</summary>
        public Npc AssembleGenerated(NpcDefine define, NpcAssemblySource source = NpcAssemblySource.Generated)
        {
            if (source == NpcAssemblySource.Template) return null;
            var ctx = NpcDefineMgr.ToBirthContext(define);
            ctx.AssemblySource = source;
            ctx.MainNpc = new Npc(Soul.NewId());
            using var assembly = new NpcAssembly(this, ctx.MainNpc);
            InitializeSystems(ctx);
            TraitSystem.OnEntityBorn(ctx);
            return assembly.Complete();
        }

        /// <summary>依次初始化角色的生理、位置及其余领域数据</summary>
        private void InitializeSystems(BirthContext ctx)
        {
            BioSystem.OnEntityBorn(ctx);
            AppearanceSystem.OnEntityBorn(ctx);
            PositionSystem.OnEntityBorn(ctx);
            BackpackSystem.OnEntityBorn(ctx);
            InventorySystem.OnEntityBorn(ctx);
            CardSystem.OnEntityBorn(ctx);
            CultivationSystem.OnEntityBorn(ctx);
            HealthSystem.OnEntityBorn(ctx);
            PersonalitySystem.OnEntityBorn(ctx);
            BehaviorSystem.OnEntityBorn(ctx);
            StorySystem.OnEntityBorn(ctx);
        }

        /// <summary>从模板条目重建有效格和本命物本体，供装配和编辑器使用。</summary>
        public static NpcBackpackData ResolveTemplateSpace(NpcDefine template, CultivationDefine cultivation,
            Func<string, CardDefine?> findCard, Func<string, ShapeDefine?> findShape)
        {
            var main = cultivation.GetBackpackDefinition(1, findCard(cultivation.ID), findShape);
            var layout = new NpcBackpackData
            {
                Path = template.NpcType == NpcTypes.NpcType.Human ? cultivation.PathType : PracticePath.None
            };
            var attachments = new List<(List<BackpackCell> Body, List<BackpackCell> Expansion)>();
            if (template.VitalItemLayout is { } vital)
            {
                layout.MainOrigin = BackpackCoordinates.ToCell(vital.MainBackpackOrigin);
                foreach (int index in vital.PlacementIndices)
                {
                    var entry = template.InitCardPlacements[index - 1];
                    var body = BackpackCoordinates.RotateShape(findCard(entry.Key)!, findShape, entry.Rotation, out var expansion);
                    attachments.Add(NpcSystemBackpack.JoinVitalItem(main, layout.MainOrigin, entry.Value.Value, body, expansion).Value);
                }
            }
            NpcSystemBackpack.ComposeSpace(layout, main, attachments);
            return layout;
        }

        /// <summary>按模板生成候选卡组和占格，绑定主功法及装备。</summary>
        private void AssembleTemplateBackpack(Npc npc, NpcDefine define, NpcCardData data, NpcBackpackData templateSpace)
        {
            foreach (var entry in define.InitCardPlacements)
            {
                var card = CardSystem.GainCard(data, entry.Key);
                NpcSystemBackpack.SetPosition(templateSpace, card, entry.Value.Value, entry.Rotation);
                data.Field.Add(card.Id);
            }

            // 同名卡按模板条目绑定，未指定条目时按唯一的定义 ID 取卡。
            Card ResolveBinding(string cardId, int? placementIndex) => data.AllCards
                .Where((card, index) => !placementIndex.HasValue || index + 1 == placementIndex)
                .Single(card => card.DefineId == cardId);

            var progress = define.InitGongFa.ToDictionary(
                entry => ResolveBinding(entry.DefineId, entry.PlacementIndex).Id, entry => entry.CurrentPoint);
            foreach (var card in data.AllCards)
            {
                var cultivation = CultivationDefineMgr.Instance.Get(card.DefineId);
                if (cultivation == null) continue;
                var gongfa = GongFaMgr.Instance.InstantiateFromDefine(card.Id, cultivation);
                // 模板已显式装配起始卡组，只恢复修炼起点；未来跨过的节点才发奖。
                gongfa.CurrentPoint = Math.Clamp(progress.GetValueOrDefault(card.Id), 0, cultivation.MaxPoint);
                npc.AddGongFa(gongfa);
            }
            foreach (var entry in define.InitEquip)
            {
                var card = ResolveBinding(entry.CardID, entry.PlacementIndex);
                var equip = Equip.FromDefine(EquipDefineMgr.Instance.Get(entry.EquipID));
                equip.Id = card.Id;
                EquipMgr.Instance.Add(card.Id, equip);
                // 模板招式按显式位置装配。有道途的模板按占格推导装备标记。
                if (templateSpace.Path == PracticePath.None) data.EquippedFaBao.Add(card.Id);
            }
            for (int i = 0; i < define.InitCardPlacements.Count; i++)
            {
                if (define.InitCardPlacements[i].ParentPlacementIndex is not int parentIndex) continue;
                data.AllCards[i].ParentCardId = data.AllCards[parentIndex - 1].Id;
            }
            data.MainGongFaCardId = data.AllCards.Single(c => c.DefineId == define.MainGongFaId).Id;
            data.MainGongFaLevel = 1;
        }

        // 出生、临时装配都要成套登记系统数据。未完成时连同候选卡和叙事状态一起撤销。
        private sealed class NpcAssembly(NpcMgr manager, Npc npc, NpcCardData? candidateCards = null) : IDisposable
        {
            private bool completed;

            internal Npc Complete()
            {
                completed = true;
                return npc;
            }

            /// <summary>清理未提交的装配，保留创建过程中原有的报错。</summary>
            public void Dispose()
            {
                if (completed) return;
                if (candidateCards != null)
                {
                    var registered = manager.CardSystem.Contains(npc.Id) ? manager.CardSystem.GetData(npc.Id).AllCardIds : [];
                    foreach (int id in candidateCards.AllCardIds.Except(registered))
                        CardMgr.Instance?.UnregisterCard(id);
                }
                manager.CleanupFailedWorldBirth(npc);
            }
        }

        /// <summary>清理世界角色出生失败留下的组件和索引</summary>
        internal void CleanupFailedWorldBirth(Npc npc)
        {
            // 造壳时就登记属性块。授书失败和位面落地失败都可能进入这里，只清理本次实例一次。
            if (ReferenceEquals(StatMgr.Instance.GetBlock(npc, npc.Id), npc.Stats))
                RemoveCore(npc.Id, npc);
        }

        /// <summary>登记已装配的临时角色。编号、装配或先天份额不满足时返回 false，保留原角色供重试。</summary>
        public override bool Add(int id, Npc npc)
        {
            if (id != npc.Id) return false;
            if (GetById(id) is { } registered) return ReferenceEquals(registered, npc);
            // 已注销或尚未装配的角色缺少持有表，不能当作没有先天特质直接登记。
            if (!BioSystem.Contains(id) || !HealthSystem.Contains(id) ||
                !TraitSystem.Contains(id) || !StorySystem.Contains(id)) return false;
            var pool = TalentMgr.Instance;
            foreach (var trait in TraitSystem.ActiveDefinitions(id))
                if (!pool.IsBonus(npc, trait) && !pool.CanGrant(trait)) return false;
            return base.Add(id, npc);
        }

        /// <summary>注销角色并清理其持卡、位置和各系统数据。</summary>
        public override void Remove(int id) => RemoveCore(id);

        /// <summary>解除角色登记并清理持卡、位置和各系统数据</summary>
        private void RemoveCore(int id, Npc knownNpc = null)
        {
            // 正常注销和失败装配共用清理，不再只删除实体字典中的壳。
            var removed = knownNpc ?? GetById(id);
            bool hadData = removed != null || BioSystem.Contains(id) || PositionSystem.Contains(id);
            // 世界逆序关闭时组织已释放。普通注销只清理名册中的引用。
            if (removed != null) SectMgr.Instance?.MemberSystem.RemoveNpc(id);
            if (TrainMgr.Instance?.GetByNpcId(id) is { } train)
                TrainMgr.Instance.RemoveTrain(train.Id);
            StorySystem.Unregister(id);
            if (CardSystem.Contains(id))
                foreach (var card in CardSystem.GetData(id).AllCards)
                    CardMgr.Instance?.UnregisterCard(card.Id);
            BioSystem.Unregister(id); AppearanceSystem.Unregister(id);
            HealthSystem.Unregister(id);
            PositionSystem.Unregister(id); TraitSystem.Unregister(id);
            CardSystem.Unregister(id); CultivationSystem.Unregister(id);
            InventorySystem.Unregister(id);
            BackpackSystem.Unregister(id);
            PersonalitySystem.Unregister(id); BehaviorSystem.Unregister(id);
            if (hadData) StatMgr.Instance.RemoveBlock(id, typeof(Npc));
            base.Remove(id);
        }

        /// <summary>在分配角色编号前解析开局模板和首份奖励。试战摆位只留在模板中。</summary>
        internal BirthContext CreatePlayerBirthContext()
        {
            var id = GlobalSettingMgr.Instance!.GetString("OpeningNpcId");
            var context = NpcDefineMgr.ToBirthContext(NpcDefineMgr.Instance.Get(id));
            context.AssemblySource = NpcAssemblySource.Player;
            context.Set("MainGongFaId", "");
            context.Set("InitCardPlacements", new List<InitCardPlacement>());
            return context;
        }

        /// <summary>
        /// 玩家和生成角色出生后直接入世。模板只用于装配，不占用出生名额。
        /// </summary>
        public Npc Birth(BirthContext ctx)
        {
            if (ctx.AssemblySource == NpcAssemblySource.Template) return null;
            ctx.MainNpc = new Npc(Soul.NewId());
            using var assembly = new NpcAssembly(this, ctx.MainNpc);
            GlyphMgr.Instance.GeneratorNpc(ctx);
            InitializeSystems(ctx);

            // 初始 Trait 可能发卡，等持卡、背包和修炼数据就绪后再授予。
            TraitSystem.OnEntityBorn(ctx);
            // 出生授予已逐项核对天道库存，随即登记。只有临时装配隔时入世才需要再次核对。
            return base.Add(ctx.MainNpc.Id, ctx.MainNpc) ? assembly.Complete() : null;
        }
    }
}
