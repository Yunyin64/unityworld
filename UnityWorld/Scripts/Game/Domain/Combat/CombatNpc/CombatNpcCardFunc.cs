using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain.Combat
{
    public partial class CombatNpc
    {
        /// <summary>当前在背包运转的卡牌</summary>
        protected List<CombatCard> Field { get; set; } = new();

        /// <summary>候补池：静默，不Tick、不占SP</summary>
        protected List<CombatCard> Reserve { get; set; } = new();

        /// <summary>待处理的场上卡增删队列</summary>
        private readonly Queue<(CombatFieldChangeType Type, CombatCard Card,
            PresentationOrigin Origin, string RemovalReason)> _changes = new();

        /// <summary>返回本角色当前的场上卡列表</summary>
        public List<CombatCard> GetField()
        {
            return Field;
        }

        /// <summary>获取候补池</summary>
        public List<CombatCard> GetReserve()
        {
            return Reserve;
        }

        private readonly HashSet<int> _initialCards = new();

        /// <summary>从本场卡组中移除已登记销毁的实例。</summary>
        internal void DestroyMarkedCards()
        {
            var toRemove = CardData.AllCards.OfType<CombatCard>()
                .Where(card => card.MarkedForDestruction).ToArray();
            foreach (var card in toRemove)
            {
                // 战末仍在场的临时卡也要释放占格和监听。
                if (Field.Contains(card))
                {
                    Backpack.RemoveCard(card.Id);
                    Field.Remove(card);
                    card.Cleanup();
                }
                CardData.AllCards.Remove(card);
                CardData.AllCardIds.Remove(card.Id);
            }
        }

        /// <summary>从战末卡组汇总本场新增的普通伤口。</summary>
        internal void CollectCardSettlement(CombatantResult result)
        {
            // 只记相对主包的锚点。合成盘边缘变化时，世界侧按新原点投影完整卡形。
            var origin = BackpackData.MainOrigin;
            result.GainedWounds = CardData.AllCards
                .OfType<CombatCard>()
                .Where(card => !_initialCards.Contains(card.Id) && !card.MarkedForDestruction &&
                    card.IsWound && !card.IsTemp)
                .Select(card =>
                {
                    if (Backpack.GetCardPosition(card.Id) is not { } position)
                        return (card.Id, card.DefineId, (BackpackCell?)null);
                    var cell = BackpackCoordinates.ToCell(position);
                    return (card.Id, card.DefineId, (BackpackCell?)
                        new BackpackCell(cell.X - origin.X, cell.Y - origin.Y));
                })
                .ToArray();
        }

        /// <summary>汇总本场各消耗卡的初始及剩余次数</summary>
        internal IReadOnlyList<CombatConsumptionResult> GetConsumptionResults()
        {
            return Array.AsReadOnly(CardData.AllCards.OfType<CombatCard>().Where(card => _initialCards.Contains(card.Id) && card.InitialConsumeStack >= 0)
                .OrderBy(card => card.Id)
                .Select(card =>
                {
                    var ctx = new APIContext { Caster = this, SourceCard = card, Scene = Scene };
                    card.RunKeywordHooks("OnCollectSettlement", ctx);
                    int remaining = card.GetStack();
                    return new CombatConsumptionResult(card.Id, card.InitialConsumeStack, remaining, remaining)
                    {
                        RemoveFromInventory = ctx.GetValue("RemoveFromInventory", false)
                    };
                }).ToArray());
        }

        /// <summary>按场上列表下标取卡</summary>
        public CombatCard GetCardByIndex(int index)
        {
            return Field[index];
        }

        /// <summary>查找卡牌在场上列表中的下标</summary>
        public int GetIndexByCard(CombatCard card)
        {
            return Field.IndexOf(card);
        }

        /// <summary>请求通过普通效果移除卡牌。相同卡的重复请求只会实际离场一次。</summary>
        public void RemoveCombatCard(CombatCard card) => QueueCardRemoval(card, "Effect");

        /// <summary>请求治愈场上的伤势，实际离场后才通知监听者。</summary>
        internal void HealWound(CombatCard card) => QueueCardRemoval(card, "WoundHealed");

        /// <summary>把带原因和回放来源的卡牌移除请求入队</summary>
        internal void QueueCardRemoval(CombatCard card, string reason)
        {
            if (IsRemovalProtected(card)) return;
            _changes.Enqueue((CombatFieldChangeType.Remove, card, Scene.CapturePresentationOrigin(), reason));
            if (Field.Contains(card)) Scene.MarkPresentationEffect();
        }

        private bool IsRemovalProtected(CombatCard card) =>
            card.IsMainCard() || card.IsVitalCard() || Backpack.IsEquipped(card.Id);

        /// <summary>把卡牌入场请求连同回放来源入队</summary>
        public void AddCombatCard(CombatCard card)
        {
            _changes.Enqueue((CombatFieldChangeType.Add, card, Scene.CapturePresentationOrigin(), ""));
            if (Scene.PresentationRecordingEnabled && CanObserveAdd(card)) Scene.MarkPresentationEffect();
        }
        // 只做无副作用的请求有效性检查；验证失败仍由原 DealFieldChange 路径负责抛出。
        /// <summary>预查卡牌入场是否能找到可用位置</summary>
        private bool CanObserveAdd(CombatCard card)
            => card != null && !Backpack.Placements.ContainsKey(card.Id) && Backpack.FindPlacement(card, card.IsWound) != null;
        
        /// <summary>立即滑动本角色背包中的卡牌，成功移动才返回 true。外部效果可指定发起者和来源卡。</summary>
        public bool SlideCombatCard(CombatCard card, CombatCardSlideType direction, CombatNpc mover = null, CombatCard sourceCard = null)
            => Backpack.TrySlide(card, direction, mover, sourceCard);

        /// <summary>检查同一候补实例能否加入本场运转池。</summary>
        internal bool CanDeploy(CombatCard card) => Scene?.IsRunning == true && IsActive && card != null &&
            ReferenceEquals(card.Owner, this) && Reserve.Contains(card) && !card.MarkedForDestruction &&
            (long)GetSp() + card.GetSize() <= GetSpMax();

        /// <summary>指定候补牌随机找位，或沿执行牌效的卡当前占格的六个固定方向找位。</summary>
        public bool TryDeploy(CombatCard card, CombatCardSlideType direction, CombatCard sourceCard)
        {
            if (!CanDeploy(card)) return false;
            IReadOnlyList<BackpackCell> reference = ReferenceEquals(sourceCard?.Owner, this)
                ? Backpack.GetCardCells(sourceCard.Id) : [];
            var positions = Backpack.FindPlacementAnchors(card.BaseData.Shape, direction, reference);
            if (positions.Count == 0) return false;
            int index = direction == CombatCardSlideType.Random && positions.Count > 1 ? Scene.RandomIndex(positions.Count) : 0;
            return TryDeploy(card, positions[index]);
        }

        /// <summary>尝试将指定候补实例部署到公开锚点。成功后启动该实例的在场效果。</summary>
        public bool TryDeploy(CombatCard card, BackpackPosition position)
        {
            if (!CanDeploy(card) || !Backpack.TryInsertDeployed(card, position, out var replaced)) return false;
            Reserve.Remove(card);
            Field.Add(card);
            card.ClearAssignedMana();
            Scene.MarkPresentationEffect();
            if (Scene.PresentationRecordingEnabled)
                Scene.RecordPresentation(CombatPresentationKind.CardAddedToBackpack, this, card,
                    added: new CardAddedPresentation(CombatScene.PresentationCopy(replaced.Select(pair =>
                        new PresentationManaCell(new PresentationCell(pair.Key.X, pair.Key.Y), pair.Value.ToString())))));

            // 候补在开战前已初始化脚本。此处只启动它的在场生命周期。
            card.Start();
            ClampResources();
            Scene.NotifyCardEnteredField(card);
            foreach (var pair in replaced)
                if (pair.Value.Equals(ElementType.Dust)) Backpack.DispatchDustCleared(pair.Key);
            Log($"[Deploy] {card.DisplayName}，当前SP={GetSp()}");
            return true;
        }

        /// <summary>检查场上实例是否能召回，供选卡和结算共用。</summary>
        internal bool CanRecall(CombatCard card) => Scene?.IsRunning == true && IsActive && card != null &&
            ReferenceEquals(card.Owner, this) && Field.Contains(card) && Backpack.Placements.ContainsKey(card.Id) &&
            !card.MarkedForDestruction && !card.CheckPhase(CombatCardPhase.InPending) &&
            !ReferenceEquals(PendingSlot?.SourceCard, card) && !IsRemovalProtected(card);

        /// <summary>腾出实际占格和 SP，停止在场效果后把原实例放进候补。</summary>
        public bool TryRecall(CombatCard card)
        {
            if (!CanRecall(card)) return false;
            var recalled = Scene.PresentationRecordingEnabled ? CombatScene.PresentationCard(card) : null;
            var removed = Backpack.RemoveCard(card.Id, clearMana: true);
            Field.Remove(card);
            if (CurrentZhaoShiCardId == card.Id) InitZhaoShiRotation();

            // RemoveCard 已移除整条摆放（含朝向）。回放保留原位置，再部署时使用初始卡形。
            if (recalled != null)
                Scene.RecordPresentation(CombatPresentationKind.CardRecalledFromBackpack, this, cardSnapshot: recalled);

            // 离场回调收尾前，这张卡不能重新部署。
            APIContext left;
            try
            {
                card.Thaw();
                card.ClearRoot();
                left = EndCardPresence(card, "Recall", acceptDestruction: false);
            }
            finally
            {
                Reserve.Add(card);
                CardData.Reserve.Add(card.Id);
            }

            Scene.MarkPresentationEffect();
            Scene.TriggerCombatEvent("OnCardLeave", left);
            foreach (var pair in removed)
                if (pair.Value.Equals(ElementType.Dust)) Backpack.DispatchDustCleared(pair.Key);
            Log($"[Recall] {card.DisplayName}，当前SP={GetSp()}");
            return true;
        }

        private APIContext EndCardPresence(CombatCard card, string reason, bool acceptDestruction)
        {
            card.ClearAssignedMana();
            var left = new APIContext { Caster = this, SourceCard = card, Scene = Scene };
            left.Set("RemovalReason", reason);
            card.InvokeOwnHook("OnLeave", left);
            card.DispatchKeywordHooks("OnLeave", left, acceptDestruction: acceptDestruction);
            card.End();
            ClampResources();
            return left;
        }

        // ── 招式轮转 ──────────────────────────────────────────

        /// <summary>筛出本角色场上的全部招式卡</summary>
        public List<CombatCard> GetZhaoShiList()
        {
            return Field.Where(c => c.IsZhaoShi).ToList();
        }

        /// <summary>检查招式实例的已装备父来源，父卡的摆放与激活状态不参与判断。</summary>
        public bool HasCombatFormSource(CombatCard card) => card.ParentCardId != card.Id &&
            CardData.EquippedFaBao.Contains(card.ParentCardId) &&
            _battleEquipment.TryGetValue(card.ParentCardId, out var equip) && equip.FormList.Contains(card.DefineId);

        /// <summary>读取招式轮转当前指向的卡牌编号</summary>
        public int GetCurrentZhaoShiCardId()
        {
            return CurrentZhaoShiCardId;
        }

        /// <summary>设置招式轮转当前指向的卡牌编号</summary>
        public void SetCurrentZhaoShiCardId(int id)
        {
            CurrentZhaoShiCardId = id;
        }



        /// <summary>将招式轮转指向首张招式卡，无招式时清空</summary>
        public void InitZhaoShiRotation()
        {
            var list = GetZhaoShiList();
            CurrentZhaoShiCardId = list.Count > 0 ? list[0].Id : -1;
        }

        // ── 统一处理队列 ──────────────────────────────────────────

        /// <summary>处理场上卡变化队列，同步背包并派发事件</summary>
        public void DealFieldChange()
        {
            while (_changes.Count > 0)
            {
                var (changeType, card, origin, removalReason) = _changes.Dequeue();
                using var presentationOrigin = Scene.EnterPresentationOrigin(origin);
                switch (changeType)
                {
                    case CombatFieldChangeType.Add:
                        if (card.MarkedForDestruction) break;
                        var manaBefore = card.IsWound || Scene.PresentationRecordingEnabled
                            ? Backpack.Mana.ToDictionary(p => p.Key, p => p.Value) : null;
                        var replaced = Backpack.Insert(card, card.IsWound);
                        // 原背包在入场时创建空蓄灵；现在由战斗卡重置自己的状态。
                        card.ClearAssignedMana();
                        Field.Add(card);
                        card.Owner = this;
                        card.PreStart();
                        card.Start();
                        if (Scene.PresentationRecordingEnabled && manaBefore != null)
                            Scene.RecordPresentation(CombatPresentationKind.CardAddedToBackpack, this, card, origin,
                                added: new CardAddedPresentation(CombatScene.PresentationCopy(replaced.Select(c =>
                                    new PresentationManaCell(new PresentationCell(c.X, c.Y), manaBefore[c].ToString())))));
                        Scene.NotifyCardEnteredField(card);
                        foreach (var cell in replaced)
                        {
                            if (manaBefore != null && manaBefore[cell].Equals(ElementType.Dust))
                                Backpack.DispatchDustCleared(cell);
                            Log($"伤口替代灵元 卡={card.DefineId} 格({cell.X + 1},{cell.Y + 1})");
                        }
                        Log($"[Field+] {card.DisplayName}，当前SP={GetSp()}");
                        if (card.IsWound)
                        {
                            var gained = new APIContext { Caster = this, SourceCard = card, Scene = Scene };
                            gained.Set("WoundSize", card.GetSize());
                            Scene.TriggerCombatEvent("OnWoundGained", gained);
                        }
                        break;

                    case CombatFieldChangeType.Remove:
                        if (!Field.Contains(card) && !Reserve.Contains(card)) break;
                        var healed = removalReason == "WoundHealed" && Field.Contains(card) && card.IsWound;
                        if (Field.Contains(card)) Backpack.RemoveCard(card.Id);
                        Field.Remove(card);
                        Reserve.Remove(card);
                        CardData.Reserve.Remove(card.Id);
                        var left = EndCardPresence(card, removalReason, acceptDestruction: true);
                        Scene.TriggerCombatEvent("OnCardLeave", left);
                        if (healed)
                        {
                            // 只销毁本场治愈的新伤，旧伤仍按原样留在世界角色手中。
                            if (!_initialCards.Contains(card.Id) && !card.IsTemp)
                                card.MarkedForDestruction = true;
                            left.Set("WoundSize", card.GetSize());
                            Scene.TriggerCombatEvent("OnWoundHealed", left);
                        }
                        Log($"[Field-] {card.DisplayName}，当前SP={GetSp()}");
                        break;
                }
            }
            // 招式轮转 Fallback：当前卡不在 Field 中时重置
            if (CurrentZhaoShiCardId != -1 && !Field.Any(c => c.Id == CurrentZhaoShiCardId))
            {
                var list = GetZhaoShiList();
                CurrentZhaoShiCardId = list.Count > 0 ? list[0].Id : -1;
            }
        }
    }
}
