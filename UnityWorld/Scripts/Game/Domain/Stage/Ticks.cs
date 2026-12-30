namespace UnityWorld.Game.Domain;

/// <summary>同一对象的计时器共用步数，各自保存起点。重置一个键不会影响其他键。</summary>
public sealed class Ticks
{
    private int elapsed;
    private readonly Dictionary<string, double> starts = new() { ["Current"] = 0 };
    internal Action? Changed;

    /// <summary>读取已过时步，赋值时创建计时器或调整它的起点。</summary>
    public double this[string key]
    {
        get => elapsed - starts[key];
        set { starts[key] = elapsed - value; Changed?.Invoke(); }
    }

    /// <summary>所有计时器同时前进一个自然时步。</summary>
    public void Tick() { elapsed++; Changed?.Invoke(); }

    /// <summary>移除指定的计时器。</summary>
    public bool Remove(string key) => starts.Remove(key);
}
