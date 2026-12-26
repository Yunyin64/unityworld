using NLua;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>本次遭遇使用的定义和可选脚本。已有脚本的状态不与其他遭遇共享。</summary>
    internal sealed class StoryEffectEntry : IDisposable
    {
        internal StoryBaseDefine Define { get; }
        internal LuaTable? Table { get; }

        internal LuaFunction? Condition { get; }
        internal LuaFunction? Action { get; }

        internal StoryEffectEntry(StoryBaseDefine define)
        {
            Define = define;
            var filePath = define.ScriptPath;
            bool needsAction = define is OptionDefine && define.Actions.Count == 0;
            if (!needsAction && !File.Exists(filePath)) return;

            Table = LuaMgr.Instance.LoadScriptTable(filePath);
            string condition = define is StoryDefine ? "CanTrigger" : "CanChoose";
            var hooks = Table.Keys.OfType<string>().Where(key => key == condition || key == "Apply")
                .ToDictionary(key => key, key => (LuaFunction)Table[key]);
            Condition = hooks.GetValueOrDefault(condition);
            Action = needsAction ? hooks["Apply"] : hooks.GetValueOrDefault("Apply");
        }

        /// <summary>候选被淘汰、选项结束或离开世界时放开 Lua 引用。</summary>
        public void Dispose()
        {
            Action?.Dispose();
            Condition?.Dispose();
            Table?.Dispose();
        }
    }
}
