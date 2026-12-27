using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public partial class StageNpc
    {
        /// <summary>当前在背包运转的卡牌</summary>
        private List<StageCard> Field { get; } = new();

        /// <summary>候补池：静默，不Tick、不占SP</summary>
        private List<StageCard> Reserve { get; } = new();

        /// <summary>待处理的场上卡增删队列</summary>
        private readonly Queue<(StageFieldChangeType Type, StageCard Card,
            PresentationOrigin Origin, (long ChainId, List<int> Path)? Activation, string RemovalReason)> fieldChanges = new();

        /// <summary>返回本角色当前的场上卡列表</summary>
        public List<StageCard> GetField()
        {
            return Field;
        }

        /// <summary>获取候补池</summary>
        public List<StageCard> GetReserve()
        {
            return Reserve;
        }

        private readonly HashSet<int> initialCardIds = new();

        /// <summary>从本场卡组中移除已登记销毁的实例。</summary>
        internal void DestroyMarkedCards()
        {
            var toRemove = CardData.AllCards.OfType<StageCard>()
                .Where(card => card.MarkedForDestruction).ToArray();
            foreach (var card in toRemove)
            {
                // 收尾时仍在场的临时卡也要释放占格和监听。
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

        /// <summary>按指定阶段筛出场上的卡牌</summary>
        public List<StageCard> GetCards(StageCardPhase phase)
        {
            return Field.Where(c => c.CheckPhase(phase)).ToList();
        }

        /// <summary>按备战编号建立本场的场上卡和候补卡</summary>
        public void InitDeck()
        {
            if (Field.Count > 0 || Reserve.Count > 0)
                throw new InvalidOperationException("局内卡组不能重复初始化。");

            // 用快照里的同一批卡实例组装两个有序列表，不能为场上和候补分别造卡。
            var cards = CardData.AllCards.Cast<StageCard>().ToDictionary(card => card.Id);
            foreach (var card in cards.Values) card.Owner = this;
            foreach (int id in CardData.Field) Field.Add(cards[id]);
            foreach (int id in CardData.Reserve) Reserve.Add(cards[id]);

            Log($"初始化卡组，运转池={Field.ToInfoString()}, Reserve={Reserve.Count}张, 当前SP={GetSp()}");
        }

        /// <summary>按场上列表下标取卡</summary>
        public StageCard GetCardByIndex(int index)
        {
            return Field[index];
        }

        /// <summary>查找卡牌在场上列表中的下标</summary>
        public int GetIndexByCard(StageCard card)
        {
            return Field.IndexOf(card);
        }

        /// <summary>请求通过普通效果移除卡牌。相同卡的重复请求只会实际离场一次。</summary>
        public void RemoveStageCard(StageCard card) => QueueCardRemoval(card, "Effect");

        /// <summary>请求治愈场上的伤势，实际离场后才通知监听者。</summary>
        internal void HealWound(StageCard card) => QueueCardRemoval(card, "WoundHealed");

        /// <summary>把带原因和回放来源的卡牌移除请求入队</summary>
        internal void QueueCardRemoval(StageCard card, string reason)
        {
            if (IsRemovalProtected(card)) return;
            fieldChanges.Enqueue((StageFieldChangeType.Remove, card, Scene.CapturePresentationOrigin(), Scene.CaptureActivation(), reason));
            if (Field.Contains(card)) Scene.MarkPresentationEffect();
        }

        private bool IsRemovalProtected(StageCard card) =>
            card.IsMainCard() || card.IsVitalCard() || Backpack.IsEquipped(card.Id);

        /// <summary>把卡牌入场请求连同回放来源入队</summary>
        public void AddStageCard(StageCard card)
        {
            fieldChanges.Enqueue((StageFieldChangeType.Add, card, Scene.CapturePresentationOrigin(), Scene.CaptureActivation(), ""));
            if (Scene.PresentationRecordingEnabled && CanObserveAdd(card)) Scene.MarkPresentationEffect();
        }
        // 只做无副作用的请求有效性检查；验证失败仍由原 DealFieldChange 路径负责抛出。
        /// <summary>预查卡牌入场是否能找到可用位置</summary>
        private bool CanObserveAdd(StageCard card)
            => card != null && !Backpack.Placements.ContainsKey(card.Id) && Backpack.FindPlacement(card, card.IsWound) != null;

        /// <summary>立即滑动本角色背包中的卡牌，成功移动才返回 true。外部效果可指定发起者和来源卡。</summary>
        public bool SlideStageCard(StageCard card, StageCardSlideType direction, StageNpc mover = null, StageCard sourceCard = null)
            => Backpack.TrySlide(card, direction, mover, sourceCard);

        /// <summary>检查同一候补实例能否加入本场运转池。</summary>
        internal bool CanDeploy(StageCard card) => Scene?.IsRunning == true && IsActive && card != null &&
            ReferenceEquals(card.Owner, this) && Reserve.Contains(card) && !card.MarkedForDestruction &&
            (long)GetSp() + card.GetSize() <= GetSpMax();

        /// <summary>指定候补牌随机找位，或沿执行牌效的卡当前占格的六个固定方向找位。</summary>
        public bool TryDeploy(StageCard card, StageCardSlideType direction, StageCard sourceCard)
        {
            if (!CanDeploy(card)) return false;
            IReadOnlyList<BackpackCell> reference = ReferenceEquals(sourceCard?.Owner, this)
                ? Backpack.GetCardCells(sourceCard.Id) : [];
            var positions = Backpack.FindPlacementAnchors(card.BaseData.Shape, direction, reference);
            if (positions.Count == 0) return false;
            int index = direction == StageCardSlideType.Random && positions.Count > 1 ? Scene.RandomIndex(positions.Count) : 0;
            return TryDeploy(card, positions[index]);
        }

        /// <summary>尝试将指定候补实例部署到公开锚点。成功后启动该实例的在场效果。</summary>
        public bool TryDeploy(StageCard card, BackpackPosition position)
        {
            if (!CanDeploy(card) || !Backpack.TryInsertDeployed(card, position, out var replaced)) return false;
            Reserve.Remove(card);
            Field.Add(card);
            card.ClearAssignedMana();
            Scene.MarkPresentationEffect();
            if (Scene.PresentationRecordingEnabled)
                Scene.RecordPresentation(StagePresentationKind.CardAddedToBackpack, this, card,
                    added: new CardAddedPresentation(Stage.PresentationCopy(replaced.Select(pair =>
                        new PresentationManaCell(new PresentationCell(pair.Key.X, pair.Key.Y), pair.Value.ToString())))));

            // 候补在开场前已初始化脚本。此处只启动它的在场生命周期。
            card.Start();
            ClampResources();
            Scene.NotifyCardEnteredField(card);
            foreach (var pair in replaced)
                if (pair.Value.Equals(ElementType.Dust)) Backpack.DispatchDustCleared(pair.Key);
            Log($"[Deploy] {card.DisplayName}，当前SP={GetSp()}");
            return true;
        }

        /// <summary>检查场上实例是否能召回，供选卡和结算共用。</summary>
        internal bool CanRecall(StageCard card) => Scene?.IsRunning == true && IsActive && card != null &&
            ReferenceEquals(card.Owner, this) && Field.Contains(card) && Backpack.Placements.ContainsKey(card.Id) &&
            !card.MarkedForDestruction && !card.CheckPhase(StageCardPhase.InPending) &&
            !Scene.IsPending(card) && !IsRemovalProtected(card);

        /// <summary>腾出实际占格和 SP，停止在场效果后把原实例放进候补。</summary>
        public bool TryRecall(StageCard card)
        {
            if (!CanRecall(card)) return false;
            var recalled = Scene.PresentationRecordingEnabled ? Stage.PresentationCard(card) : null;
            var removed = Backpack.RemoveCard(card.Id, clearMana: true);
            Field.Remove(card);
            if (CurrentZhaoShiCardId == card.Id) InitZhaoShiRotation();

            // RemoveCard 已移除整条摆放（含朝向）。回放保留原位置，再部署时使用初始卡形。
            if (recalled != null)
                Scene.RecordPresentation(StagePresentationKind.CardRecalledFromBackpack, this, cardSnapshot: recalled);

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
            Scene.TriggerEvent("OnCardLeave", left);
            foreach (var pair in removed)
                if (pair.Value.Equals(ElementType.Dust)) Backpack.DispatchDustCleared(pair.Key);
            Log($"[Recall] {card.DisplayName}，当前SP={GetSp()}");
            return true;
        }

        private APIContext EndCardPresence(StageCard card, string reason, bool acceptDestruction)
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
        public List<StageCard> GetZhaoShiList()
        {
            return Field.Where(c => c.IsZhaoShi).ToList();
        }

        /// <summary>检查招式实例的已装备父来源，父卡的摆放与激活状态不参与判断。</summary>
        public bool HasEquippedFormSource(StageCard card) => card.ParentCardId != card.Id &&
            CardData.EquippedFaBao.Contains(card.ParentCardId) &&
            equipmentSnapshots.TryGetValue(card.ParentCardId, out var equip) && equip.FormList.Contains(card.DefineId);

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
            while (fieldChanges.Count > 0)
            {
                var (changeType, card, origin, activation, removalReason) = fieldChanges.Dequeue();
                using var presentationOrigin = Scene.EnterPresentationOrigin(origin);
                using var activationOrigin = Scene.EnterDeferredActivation(activation);
                switch (changeType)
                {
                    case StageFieldChangeType.Add:
                        if (card.MarkedForDestruction) break;
                        var manaBefore = card.IsWound || Scene.PresentationRecordingEnabled
                            ? Backpack.Mana.ToDictionary(p => p.Key, p => p.Value) : null;
                        var replaced = Backpack.Insert(card, card.IsWound);
                        // 原背包在入场时创建空蓄灵；现在由局内卡重置自己的状态。
                        card.ClearAssignedMana();
                        Field.Add(card);
                        card.Owner = this;
                        card.PreStart();
                        card.Start();
                        if (Scene.PresentationRecordingEnabled && manaBefore != null)
                            Scene.RecordPresentation(StagePresentationKind.CardAddedToBackpack, this, card, origin,
                                added: new CardAddedPresentation(Stage.PresentationCopy(replaced.Select(c =>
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
                            Scene.TriggerEvent("OnWoundGained", gained);
                        }
                        break;

                    case StageFieldChangeType.Remove:
                        if (!Field.Contains(card) && !Reserve.Contains(card)) break;
                        var healed = removalReason == "WoundHealed" && Field.Contains(card) && card.IsWound;
                        if (Field.Contains(card)) Backpack.RemoveCard(card.Id);
                        Field.Remove(card);
                        Reserve.Remove(card);
                        CardData.Reserve.Remove(card.Id);
                        var left = EndCardPresence(card, removalReason, acceptDestruction: true);
                        Scene.TriggerEvent("OnCardLeave", left);
                        if (healed)
                        {
                            // 只销毁本场治愈的新伤，旧伤仍按原样留在世界角色手中。
                            if (!initialCardIds.Contains(card.Id) && !card.IsTemp)
                                card.MarkedForDestruction = true;
                            left.Set("WoundSize", card.GetSize());
                            Scene.TriggerEvent("OnWoundHealed", left);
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
