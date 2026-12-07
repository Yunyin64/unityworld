#nullable enable
using System.Collections;
using UnityWorld.Core;

namespace UnityWorld.Game.Domain;

/// <summary>汇总一次操作的校验问题，并通过世界日志统一播报。</summary>
public sealed class ValidationMgr : IDomainMgrBase
{
    /// <summary>当前世界的校验管理器。</summary>
    public static ValidationMgr? Instance { get; private set; }

    /// <summary>当前世界使用的 NPC 背包校验器。</summary>
    public NpcBackpackValidation Backpack { get; } = new();

    /// <summary>管理器名称。</summary>
    public string Name => nameof(ValidationMgr);

    /// <summary>管理器职责。</summary>
    public string Desc => "汇总与播报校验结果";

    /// <summary>执行同一操作的独立检查，按顺序汇总问题并在失败时播报一次。</summary>
    /// <param name="operation">日志里显示的操作名称。</param>
    /// <param name="checks">各项检查直接返回是否通过和对应问题。</param>
    public (bool Success, List<string> Issues) Validate(string operation,
        params Func<(bool Success, List<string> Issues)>[] checks)
    {
        var issues = new List<string>();
        foreach (var check in checks)
        {
            try
            {
                var result = check();
                if (result.Issues is { Count: > 0 })
                    issues.AddRange(result.Issues);
                else if (!result.Success)
                    issues.Add("有一项检查未通过，未返回具体原因。");
            }
            catch (Exception error)
            {
                // 检查代码本身出错时，记录故障并继续运行其他独立检查。
                issues.Add($"检查执行失败（{error.GetType().Name}）{error.Message}");
            }
        }

        if (issues.Count == 0) return (true, issues);

        try
        {
            LogMgr.Instance?.Warn("[ValidationMgr] {0} 校验未通过{1}{2}",
                operation, Environment.NewLine, string.Join(Environment.NewLine, issues));
        }
        catch (Exception)
        {
            // 日志接收方的故障不能阻止调用方取得校验结果。
        }
        return (false, issues);
    }

    /// <summary>发布当前世界的管理器实例。</summary>
    public void Init() => Instance = this;

    /// <summary>解除当前世界的管理器实例。</summary>
    public void End()
    {
        if (ReferenceEquals(Instance, this)) Instance = null;
    }

    /// <inheritdoc />
    public void Begin() { }

    /// <inheritdoc />
    public void Tick(float deltaTime) { }

    /// <inheritdoc />
    public void Update() { }

    /// <inheritdoc />
    public void Render(float dt) { }

    /// <inheritdoc />
    public IEnumerator Save() { yield break; }

    /// <inheritdoc />
    public IEnumerator Load() { yield break; }
}
