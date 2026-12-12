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
            Npc npc = null;
            NpcCardData? candidateCards = null;
            try
            {
                if (string.IsNullOrWhiteSpace(define.MainGongFaId)) throw new InvalidOperationException("缺少 MainGongFaId。");
                var cultivation = CultivationDefineMgr.Instance.Get(define.MainGongFaId)
                    ?? throw new InvalidOperationException($"不存在功法 {define.MainGongFaId}。");
                var templateSpace = ResolveTemplateSpace(define, cultivation, CardDefineMgr.Instance.Get, ShapeDefineMgr.Instance.Get);
                var ctx = NpcDefineMgr.ToBirthContext(define);
                // 试战的冻结选择只覆盖本次装配，无需改写正式模板。
                if (appearance != null) ctx.Set("Appearance", appearance);
                ctx.AssemblySource = NpcAssemblySource.Template;
                npc = ctx.MainNpc = new Npc(Soul.NewId());
                InitializeSystems(ctx);
                candidateCards = new NpcCardData();
                AssembleTemplateBackpack(npc, define, candidateCards, templateSpace);
                TraitSystem.OnEntityBorn(ctx);
                CultivationSystem.SyncPracticePath(npc, templateSpace.Path);

                // 特质已生效，候选卡组补入特质授予的持有卡，SP 也按当前属性校验。
                foreach (var card in CardSystem.GetData(npc.Id).AllCards)
                    CardSystem.GainCard(candidateCards, card);
                var validation = ValidationMgr.Instance!;
                var result = validation.Validate($"NPC 模板 {define.ID} 装配", () =>
                    validation.Backpack.ValidateLoadout(npc, templateSpace, candidateCards));
                if (!result.Success)
                {
                    CleanupFailedAssembly(npc, candidateCards);
                    return null;
                }

                candidateCards.EquippedFaBao = NpcSystemBackpack.ResolveEquipment(templateSpace, candidateCards);
                BackpackSystem.Commit(npc, candidateCards, templateSpace);
                CultivationSystem.SelectMainForPracticeIfEmpty(npc, candidateCards.MainGongFaCardId!.Value);
                return npc;
            }
            catch (Exception ex)
            {
                if (npc != null) CleanupFailedAssembly(npc, candidateCards);
                throw new InvalidOperationException($"NPC 模板 {define.ID} 装配失败：{ex.Message}", ex);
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
            var vitalLayout = template.VitalItemLayout;
            var layout = new NpcBackpackData
            {
                Path = template.NpcType == NpcTypes.NpcType.Human ? cultivation.PathType : PracticePath.None,
                MainOrigin = BackpackCoordinates.ToCell(vitalLayout?.MainBackpackOrigin ?? new BackpackPosition(1, 1))
            };
            var indices = vitalLayout?.PlacementIndices ?? [];
            if (indices.Count > 0 && layout.Path != PracticePath.Hun)
                throw new InvalidOperationException("出战主功法道途必须为魂修才能拼接本命物。");
            if (indices.Distinct().Count() != indices.Count) throw new InvalidOperationException("本命物摆放条目重复。");

            var attachments = new List<(List<BackpackCell> Body, List<BackpackCell> Expansion)>();
            foreach (var index in indices)
            {
                if (index < 1 || index > template.InitCardPlacements.Count ||
                    template.InitCardPlacements[index - 1] is not { Value: { } position } entry)
                    throw new InvalidOperationException($"本命物条目 {index} 缺少有效位置。");
                var card = findCard(entry.Key) ?? throw new InvalidOperationException($"找不到本命物 {entry.Key}。");
                if (entry.Key == template.MainGongFaId || !NpcSystemBackpack.CanBeVitalItem(card.Keywords))
                    throw new InvalidOperationException($"卡 {entry.Key} 不能作为固定本命物。");
                var body = BackpackCoordinates.RotateShape(card, findShape, entry.Rotation, out var expansion);
                var attachment = NpcSystemBackpack.JoinVitalItem(main, layout.MainOrigin, position, body, expansion)
                    ?? throw new InvalidOperationException($"本命物 {entry.Key} 须与原主包共边并伸出至少一个扩展格。");
                attachments.Add(attachment);
            }

            if (NpcSystemBackpack.ComposeSpace(layout, main, attachments) != default)
                throw new InvalidOperationException("请将原主包和卡牌坐标换算到从 (1,1) 起的合成空间。");
            return layout;
        }

        /// <summary>按模板生成候选卡组和占格，绑定主功法及装备。</summary>
        private void AssembleTemplateBackpack(Npc npc, NpcDefine define, NpcCardData data, NpcBackpackData templateSpace)
        {
            for (int i = 0; i < define.InitCardPlacements.Count; i++)
            {
                var entry = define.InitCardPlacements[i];
                if (entry?.Value is not BackpackPosition position)
                    throw new InvalidOperationException($"位置条目 {i + 1} ({entry?.Key}) 缺少坐标。");
                var card = CardSystem.GainCard(data, entry.Key);
                if (entry.Rotation is < BackpackRotation.None or > BackpackRotation.Clockwise270)
                    throw new InvalidOperationException($"位置条目 {i + 1}（{entry.Key}）的摆放朝向无效。");
                NpcSystemBackpack.SetPosition(templateSpace, card, position, entry.Rotation);
                data.Field.Add(card.Id);
            }
            var mains = data.AllCards.Where(c => c.DefineId == define.MainGongFaId).ToList();
            if (mains.Count != 1) throw new InvalidOperationException($"主功法 {define.MainGongFaId} 必须唯一对应位置列表实例，实际 {mains.Count} 张。");

            // 按摆放下标或唯一的卡定义解析绑定对象
            Card ResolveBinding(string cardId, int? placementIndex)
            {
                if (placementIndex is int index)
                {
                    if (index < 1 || index > data.AllCards.Count || data.AllCards[index - 1].DefineId != cardId)
                        throw new InvalidOperationException($"绑定 {cardId} 的 PlacementIndex={index} 不匹配位置条目。");
                    return data.AllCards[index - 1];
                }
                var candidates = data.AllCards.Where(c => c.DefineId == cardId).ToList();
                if (candidates.Count != 1) throw new InvalidOperationException($"绑定 {cardId} 匹配 {candidates.Count} 张卡，重复定义必须指定 PlacementIndex。");
                return candidates[0];
            }

            var progress = new Dictionary<int, int>();
            foreach (var entry in define.InitGongFa)
            {
                var card = ResolveBinding(entry.DefineId, entry.PlacementIndex);
                if (!progress.TryAdd(card.Id, entry.CurrentPoint)) throw new InvalidOperationException($"功法 {entry.DefineId} 的同一实例被重复绑定。");
                if (CultivationDefineMgr.Instance.Get(entry.DefineId) == null) throw new InvalidOperationException($"不存在功法 {entry.DefineId}。");
            }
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
                if (EquipMgr.Instance.GetById(card.Id) != null) throw new InvalidOperationException($"装备实例 {card.DefineId}/{card.Id} 被重复绑定。");
                var equipDefine = EquipDefineMgr.Instance.Get(entry.EquipID)
                    ?? throw new InvalidOperationException($"不存在装备定义 {entry.EquipID}。");
                var equip = Equip.FromDefine(equipDefine);
                equip.Id = card.Id;
                EquipMgr.Instance.Add(card.Id, equip);
                // 模板招式按显式位置装配。有道途的模板按占格推导装备标记。
                if (templateSpace.Path == PracticePath.None) data.EquippedFaBao.Add(card.Id);
            }
            for (int i = 0; i < define.InitCardPlacements.Count; i++)
            {
                if (define.InitCardPlacements[i].ParentPlacementIndex is not int parentIndex) continue;
                if (parentIndex < 1 || parentIndex > data.AllCards.Count || parentIndex == i + 1 ||
                    EquipMgr.Instance.GetById(data.AllCards[parentIndex - 1].Id) == null)
                    throw new InvalidOperationException($"位置条目 {i + 1}（{data.AllCards[i].DefineId}）的父装备序号 {parentIndex} 无效。");
                data.AllCards[i].ParentCardId = data.AllCards[parentIndex - 1].Id;
            }
            data.MainGongFaCardId = mains[0].Id;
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
        internal void CleanupFailedWorldBirth(Npc npc) => RemoveCore(npc.Id, npc);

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
