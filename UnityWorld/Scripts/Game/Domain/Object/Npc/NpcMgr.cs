using System.Collections;
using UnityWorld.Game.Data;
using UnityWorld.Core;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// NPC管理器：负责NPC的创建、查找、销毁，以及驱动所有NPC子系统Tick
    /// </summary>
    public class NpcMgr: DomainMgrBase<Npc>, ISoulBase
    {
        /// <summary>当前角色管理器</summary>
        public static NpcMgr Instance { get; private set; }

        // ── 子系统 ────────────────────────────────────────
        /// <summary>角色生理系统</summary>
        public NpcSystemBio BioSystem { get; } = new();
        /// <summary>角色基础外观及显示外观。</summary>
        public NpcSystemAppearance AppearanceSystem { get; } = new();
        /// <summary>角色修行系统</summary>
        public NpcSystemCultivation CultivationSystem { get; } = new();
        /// <summary>角色持卡系统</summary>
        public NpcSystemCard CardSystem { get; } = new();
        /// <summary>角色物品栏系统。</summary>
        public NpcSystemInventory InventorySystem { get; } = new();
        /// <summary>角色备战背包系统</summary>
        public NpcSystemBackpack BackpackSystem { get; } = new();
        /// <summary>角色位置系统</summary>
        public NpcSystemPosition PositionSystem { get; } = new();
        /// <summary>角色行为系统</summary>
        public NpcSystemBehavior BehaviorSystem { get; } = new();
        /// <summary>角色特质系统</summary>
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
        /// <summary>初始化普通 NPC 共用的 Trait 生成规则。</summary>
        public override void Init()
        {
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

        /// <summary>注销全部角色，清理位置、行为和背包数据</summary>
        public override void End()
        {
            // 包括失败创建和未落地对象；新世界不继承旧位置或周移动。
            foreach (var id in _allEntities.Keys.ToArray()) RemoveCore(id);
            PositionSystem.Clear(); BehaviorSystem.Clear();
            BackpackSystem.Clear();
        }

    /// <summary>结束存档流程，当前无写入</summary>
    public override IEnumerator Save()
        {
            yield break;
        }

    /// <summary>结束读档流程，当前无读取</summary>
    public override IEnumerator Load()
        {
            yield break;
        }

        /// <summary>
        /// 从 NpcDefine 模板直接组装 NPC（无因果，不走 Birth/GlyphMgr）。
        /// 候选配装通过校验后才提交。配装不合法时返回 null。
        /// </summary>
        public Npc Assemble(NpcDefine define, Dictionary<string, string>? appearance = null)
        {
            var cultivation = CultivationDefineMgr.Instance.Get(define.MainGongFaId);
            var templateSpace = ResolveTemplateSpace(define, cultivation, CardDefineMgr.Instance.Get, ShapeDefineMgr.Instance.Get);
            var ctx = NpcDefineMgr.ToBirthContext(define);
            // 试战的冻结选择只覆盖本次装配，无需改写正式模板。
            if (appearance != null) ctx.Set("Appearance", appearance);
            ctx.AssemblySource = NpcAssemblySource.Template;
            var npc = ctx.MainNpc = new Npc(Soul.NewId());
            var candidateCards = new NpcCardData();
            try
            {
                InitializeSystems(ctx);
                AssembleTemplateBackpack(npc, define, candidateCards, templateSpace);
                TraitSystem.OnEntityBorn(ctx);
                CultivationSystem.SyncPracticePath(npc, templateSpace.Path);

                // 特质已生效，候选卡组补入特质授予的持有卡，SP 也按当前属性校验。
                foreach (var card in CardSystem.GetData(npc.Id).AllCards)
                    CardSystem.GainCard(candidateCards, card);
                if (!ValidationMgr.Instance!.Backpack.ValidateLoadout(npc, templateSpace, candidateCards).Success)
                {
                    CleanupFailedAssembly(npc, candidateCards);
                    return null;
                }

                candidateCards.EquippedFaBao = NpcSystemBackpack.ResolveEquipment(templateSpace, candidateCards);
                BackpackSystem.Commit(npc, candidateCards, templateSpace);
                CultivationSystem.SelectMainForPracticeIfEmpty(npc, candidateCards.MainGongFaCardId!.Value);
                return npc;
            }
            catch
            {
                CleanupFailedAssembly(npc, candidateCards);
                throw;
            }
        }

        /// <summary>玩家/生成 NPC 及专用测试的显式非模板入口，保留旧自动发牌能力。</summary>
        public Npc AssembleGenerated(NpcDefine define, NpcAssemblySource source = NpcAssemblySource.Generated)
        {
            if (source == NpcAssemblySource.Template) throw new InvalidOperationException("模板必须通过 Assemble 装配。");
            var ctx = NpcDefineMgr.ToBirthContext(define);
            ctx.AssemblySource = source;
            ctx.MainNpc = new Npc(Soul.NewId());
            try
            {
                InitializeSystems(ctx);
                TraitSystem.OnEntityBorn(ctx);
                return ctx.MainNpc;
            }
            catch
            {
                CleanupFailedAssembly(ctx.MainNpc);
                throw;
            }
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
            CultivationSystem.OnEntityBorn(ctx); PersonalitySystem.OnEntityBorn(ctx);
            BehaviorSystem.OnEntityBorn(ctx);
        }

        /// <summary>从模板条目重建有效格和本命物本体，供装配和编辑器使用。</summary>
        public static NpcBackpackData ResolveTemplateSpace(NpcDefine template, CultivationDefine cultivation,
            Func<string, CardDefine?> findCard, Func<string, ShapeDefine?> findShape)
        {
            var main = cultivation.GetBackpackDefinition(1);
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

        /// <summary>清理失败角色及未随候选配装提交的卡牌实例。</summary>
        private void CleanupFailedAssembly(Npc npc, NpcCardData? candidateCards = null)
        {
            if (candidateCards != null)
            {
                var registered = CardSystem.Contains(npc.Id) ? CardSystem.GetData(npc.Id).AllCardIds : [];
                foreach (int id in candidateCards.AllCardIds.Except(registered))
                    CardMgr.Instance?.UnregisterCard(id);
            }
            RemoveCore(npc.Id, npc);
        }

        /// <summary>清理世界角色出生失败留下的组件和索引</summary>
        internal void CleanupFailedWorldBirth(Npc npc)
        {
            // 造壳时就登记属性块。授书失败和位面落地失败都可能进入这里，只清理本次实例一次。
            if (ReferenceEquals(StatMgr.Instance.GetBlock(npc, npc.Id), npc.Stats))
                RemoveCore(npc.Id, npc);
        }

        /// <summary>临时装配不占名额，角色实际登记时再次核对本世界仍可用的先天份额。</summary>
        public override void Add(int id, Npc npc)
        {
            if (id != npc.Id) throw new ArgumentException("角色编号与实例不符。", nameof(id));
            if (GetById(id) is { } registered)
            {
                if (ReferenceEquals(registered, npc)) return;
                throw new InvalidOperationException($"角色编号 {id} 已由其他实例登记。");
            }
            // 已注销或尚未装配的角色缺少持有表，不能当作没有先天特质直接登记。
            if (!BioSystem.Contains(id) || !TraitSystem.Contains(id))
                throw new InvalidOperationException($"角色 {id} 缺少生理或特质数据，无法入世。");
            var pool = TalentMgr.Instance ?? throw new InvalidOperationException("天道库存尚未初始化。");
            foreach (var trait in TraitSystem.ActiveDefinitions(id))
                if (!pool.IsBonus(npc, trait) && !pool.CanGrant(trait))
                    throw new InvalidOperationException($"无法接入角色，{trait.DisplayName} 的天道库存已用尽。");
            base.Add(id, npc);
        }

        /// <summary>检查世界可修改后注销指定角色</summary>
        public override void Remove(int id)
        {
            WorldMgr.EnsureMutable();
            RemoveCore(id);
        }

        /// <summary>解除角色登记并清理持卡、位置和各系统数据</summary>
        private void RemoveCore(int id, Npc knownNpc = null)
        {
            // 正常注销和失败装配共用清理，不再只删除实体字典中的壳。
            bool hadData = knownNpc != null || GetById(id) != null || BioSystem.Contains(id) || PositionSystem.Contains(id);
            if (CardSystem.Contains(id))
                foreach (var card in CardSystem.GetData(id).AllCards)
                    CardMgr.Instance?.UnregisterCard(card.Id);
            // 探索获得的行为卡由持卡管理器保存，角色注销时一并释放。
            BehaviorCardMgr.Instance?.RemoveNpcCards(id);
            BioSystem.Unregister(id); AppearanceSystem.Unregister(id);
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
            string id = GlobalSettingMgr.Instance!.GetString("OpeningNpcId");
            if (string.IsNullOrWhiteSpace(id))
                throw new InvalidDataException("GlobalSetting.json 的 OpeningNpcId 不能为空。");
            var template = NpcDefineMgr.Instance.Get(id)
                ?? throw new InvalidDataException($"找不到开局人物模板 {id}。");
            if (template.InitialTraits is not { Length: > 0 })
                throw new InvalidDataException($"开局人物模板 {id} 没有配置 InitialTraits。");
            foreach (string traitId in template.InitialTraits)
                if (string.IsNullOrWhiteSpace(traitId) || TraitDefineMgr.Instance.Get(traitId)?.Type != nameof(Npc))
                    throw new InvalidDataException($"开局人物模板 {id} 的 NPC 特质 '{traitId}' 无效。");

            if (template.InitGongFa is not [var book] || string.IsNullOrWhiteSpace(book.DefineId))
                throw new InvalidDataException($"开局人物模板 {id} 的 InitGongFa 需要指定一本功法。");
            if (book.CurrentPoint != 0)
                throw new InvalidDataException($"开局人物模板 {id} 的功法 {book.DefineId} 应从 0 点开始。");
            var method = CultivationDefineMgr.Instance.Get(book.DefineId)
                ?? throw new InvalidDataException($"开局人物模板 {id} 找不到功法 {book.DefineId}。");
            if (CardDefineMgr.Instance.Get(book.DefineId)?.Keywords?.Contains("GongFa") != true)
                throw new InvalidDataException($"开局人物模板 {id} 缺少同名功法卡 {book.DefineId}。");

            var rewards = (method.Points ?? []).Where(point => point?.Threshold == 0).ToArray();
            if (rewards.Length != 1 || rewards[0].Type != CultivationPointType.Card)
                throw new InvalidDataException($"开局功法 {method.ID} 需要一份 0 点固定卡牌奖励。");
            string rewardId = rewards[0].RefId;
            if (string.IsNullOrWhiteSpace(rewardId) || CardDefineMgr.Instance.Get(rewardId)?.Keywords?.Contains("FaShu") != true)
                throw new InvalidDataException($"开局功法 {method.ID} 的 0 点奖励法术 '{rewardId}' 无效。");

            // 在授书之前确定由玩家手动领奖。只覆盖新上下文，不能清空模板持有的列表。
            var context = NpcDefineMgr.ToBirthContext(template);
            context.AssemblySource = NpcAssemblySource.Player;
            context.Set("MainGongFaId", "");
            context.Set("InitCardPlacements", new List<InitCardPlacement>());
            return context;
        }

        /// <summary>
        /// NPC 诞生：造壳 → GlyphMgr 铭刻 → 各系统 OnEntityBorn → 注册到 _allEntities
        /// </summary>
        public Npc Birth(BirthContext ctx)
        {
            if (ctx.AssemblySource == NpcAssemblySource.Template)
                throw new InvalidOperationException("模板通过 Assemble 进入，Birth 只处理玩家/生成来源。");
            // 1. 造壳：分配唯一 ID，创建 Npc 实例
            ctx.MainNpc = new Npc(Soul.NewId());

            // 2. 玩法系统介入：铭刻姓名、性别等简单键值到 ctx kv
            GlyphMgr.Instance.GeneratorNpc(ctx);

            // 3. 各系统依次初始化角色数据
            BioSystem.OnEntityBorn(ctx);
            AppearanceSystem.OnEntityBorn(ctx);
            PositionSystem.OnEntityBorn(ctx);
            BackpackSystem.OnEntityBorn(ctx);
            InventorySystem.OnEntityBorn(ctx);
            CardSystem.OnEntityBorn(ctx);
            CultivationSystem.OnEntityBorn(ctx);
            PersonalitySystem.OnEntityBorn(ctx);
            BehaviorSystem.OnEntityBorn(ctx);

            // 初始 Trait 可能发卡，等持卡、背包和修炼数据就绪后再授予。
            TraitSystem.OnEntityBorn(ctx);

            // 4. 注册到 _allEntities，NPC 正式进入世界接受 Tick
            Add(ctx.MainNpc.Id, ctx.MainNpc);

            return ctx.MainNpc;
        }
    }
}
