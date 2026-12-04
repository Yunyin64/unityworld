namespace UnityWorld.Game.Data;

/// <summary>关键词的稳定 ID 和行为脚本，脚本路径相对于 Data/LuaScripts/Keywords。</summary>
public sealed record KeywordDefine(string ID, string Script);
