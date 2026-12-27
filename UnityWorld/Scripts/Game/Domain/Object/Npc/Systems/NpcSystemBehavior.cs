using UnityWorld.Core;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain;

/// <summary>管理角色主次行为槽和开始、推进、完成、中断时的故事。玩法结果由对应系统提交。</summary>
public partial class NpcSystemBehavior : NpcSystemBase<NpcBehaviorData>
{
    /// <summary>每位角色一份正式行为数据。</summary>
    protected override Dictionary<int, NpcBehaviorData> _dataTable { get; set; } = [];

    /// <summary>释放世界时不触发中断故事。</summary>
    public void Clear()
    {
        _dataTable.Clear();
        MoveProcessed = null;
        Explored = null;
        Worked = null;
        ActionBlocked = null;
    }

    /// <summary>新角色从空行为槽开始。</summary>
    public override void OnEntityBorn(BirthContext context) => Register(context.MainNpc, new NpcBehaviorData());

    /// <summary>只推进秒制行为。周行动由世界周或个人培养推进。</summary>
    public override void OnTick(Npc npc, float deltaTime)
    {
        if (!_dataTable.TryGetValue(npc.Id, out var slots)) return;
        if (slots.PrimaryBehavior is { IsWeeklyManaged: false } primary)
        {
            Advance(npc.Id, primary, deltaTime);
            if (primary.IsFinished && slots.PrimaryBehavior == primary)
                CompletePrimary(npc.Id, primary);
        }

        // 故事可能同步增删其他行为，沿用后加入者先结算的次序。
        if (slots.SecondaryBehaviors.Count == 0) return;
        var pending = slots.SecondaryBehaviors.ToArray();
        for (int i = pending.Length - 1; i >= 0; i--)
        {
            var action = pending[i];
            if (!slots.SecondaryBehaviors.Contains(action)) continue;
            Advance(npc.Id, action, deltaTime);
            if (action.IsFinished && slots.SecondaryBehaviors.Remove(action))
                Trigger(npc.Id, action, BehaviorStoryTrigger.OnEnd);
        }
    }

    /// <summary>由秒制行为卡占用空主槽。周行动必须先由自己的入口核对地点或培养。</summary>
    public bool AddPrimary(int npcId, BehaviorData action)
    {
        if (WorldMgr.IsSavingOrLoading || action.IsWeeklyManaged || !IsIdle(npcId)) return false;
        if (action.BehaviorId == BehaviorMgr.PracticeId && !CultivationMgr.CanStartPractice(npcId)) return false;
        StartPrimary(npcId, action);
        return true;
    }

    // 各入口在取得空槽且玩法确认可以启动后才调用。读档直接 Register，绝不重发开始故事。
    internal void StartPrimary(int npcId, BehaviorData action)
    {
        GetData(npcId).PrimaryBehavior = action;
        Trigger(npcId, action, BehaviorStoryTrigger.OnStart);
    }

    internal static void Advance(int npcId, BehaviorData action, float amount)
    {
        // 行程周数只由位置系统维护。秒制的同名移动按自己的秒表推进。
        float elapsed;
        if (action.IsWeeklyManaged && action.BehaviorId == BehaviorMgr.MoveId)
            elapsed = NpcMgr.Instance.PositionSystem.GetData(npcId).ProcessedWeeks;
        else
        {
            action.ElapsedTime += amount;
            elapsed = action.ElapsedTime;
        }
        Trigger(npcId, action, BehaviorStoryTrigger.OnTick);
        Trigger(npcId, action, BehaviorStoryTrigger.OnTimer, elapsed);
    }

    // 在完成故事执行前释放原槽。故事新启动的行动不会被旧行动的清理覆盖。
    internal void CompletePrimary(int npcId, BehaviorData action)
    {
        var slots = GetData(npcId);
        if (slots.PrimaryBehavior != action) return;
        slots.PrimaryBehavior = null;
        Trigger(npcId, action, BehaviorStoryTrigger.OnEnd);
    }

    /// <summary>打断秒制主行为，周行动由对应玩法停止。</summary>
    public bool InterruptPrimary(int npcId)
    {
        if (WorldMgr.IsSavingOrLoading || GetPrimary(npcId) is not { IsWeeklyManaged: false } action) return false;
        GetData(npcId).PrimaryBehavior = null;
        Interrupt(npcId, action);
        return true;
    }

    private static void Interrupt(int npcId, BehaviorData action)
    {
        Trigger(npcId, action, BehaviorStoryTrigger.OnInterrupt);
        EventMgr.Instance?.TriggerEvent("BehaviorInterrupted",
            new { npcId, action.BehaviorId, action.ElapsedTime }, (Scope.Npc, npcId.ToString()));
    }

    /// <summary>添加可与主行为并行的秒制行为。</summary>
    public bool AddSecondary(int npcId, BehaviorData action)
    {
        if (WorldMgr.IsSavingOrLoading || action.IsWeeklyManaged || !_dataTable.TryGetValue(npcId, out var data))
            return false;
        data.SecondaryBehaviors.Add(action);
        Trigger(npcId, action, BehaviorStoryTrigger.OnStart);
        return true;
    }

    /// <summary>打断当前所有同名次要行为。</summary>
    public void RemoveSecondary(int npcId, string behaviorId)
    {
        if (WorldMgr.IsSavingOrLoading || !_dataTable.TryGetValue(npcId, out var data)) return;
        var toRemove = data.SecondaryBehaviors.Where(action => action.BehaviorId == behaviorId).Reverse().ToArray();
        foreach (var action in toRemove)
            if (data.SecondaryBehaviors.Remove(action)) Interrupt(npcId, action);
    }

    /// <summary>读取唯一主行为，空闲时为空。</summary>
    public BehaviorData? GetPrimary(int npcId) => _dataTable.GetValueOrDefault(npcId)?.PrimaryBehavior;

    /// <summary>按加入顺序读取次要行为。</summary>
    public IReadOnlyList<BehaviorData> GetSecondaries(int npcId) =>
        _dataTable.TryGetValue(npcId, out var data) ? data.SecondaryBehaviors.AsReadOnly() : Array.Empty<BehaviorData>();

    /// <summary>角色已登记且主槽空闲。</summary>
    public bool IsIdle(int npcId) => _dataTable.TryGetValue(npcId, out var slots) && slots.IsIdle;

    /// <summary>主行为是否为移动。</summary>
    public bool IsMoving(int npcId) => IsInBehavior(npcId, BehaviorMgr.MoveId);

    /// <summary>主行为是否为修炼。</summary>
    public bool IsPracticing(int npcId) => IsInBehavior(npcId, BehaviorMgr.PracticeId);

    /// <summary>主行为是否为探索。</summary>
    public bool IsExploring(int npcId) => IsInBehavior(npcId, BehaviorMgr.ExploreId);

    /// <summary>主行为是否为社交。</summary>
    public bool IsSocializing(int npcId) => IsInBehavior(npcId, BehaviorMgr.SocialId);

    /// <summary>当前主行为是否匹配给定标识。</summary>
    public bool IsInBehavior(int npcId, string behaviorId) => GetPrimary(npcId)?.BehaviorId == behaviorId;
}
