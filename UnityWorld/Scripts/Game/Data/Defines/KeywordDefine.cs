namespace UnityWorld.Game.Data;

/// <summary>关键词定义及其 Lua 行为来源。</summary>
public sealed class KeywordDefine : DefineBase
{
    /// <summary>相对于 Data/LuaScripts/Keywords 的行为脚本路径。</summary>
    public string Script { get; set; } = "";

    /// <summary>该关键词是否可作为一张卡的唯一主词。</summary>
    public bool IsMain { get; set; }

    /// <summary>不运行 Lua 的制卡和装配工具按此标记把唯一的事件段视为整卡发动入口。</summary>
    public bool UsesEventTrigger { get; set; }

    /// <summary>该关键词是否允许主动或响应牌在成功发动时提交拼点。</summary>
    public bool StartsContest { get; set; }
}
