using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>故事和选项都先执行定义中的调用，再执行同 ID Lua 的补充逻辑。</summary>
    internal static class StoryEffectFunc
    {
        internal static void Validate(StoryBaseDefine define)
        {
            foreach (var check in define.Conditions) check.Bind(APIType.Condition);
            foreach (var action in define.Actions) action.Bind(APIType.Action);

            using var script = new StoryEffectEntry(define);
        }

        internal static bool CanRun(this StoryEffectEntry script, StoryContext context)
        {
            var query = context.ForCondition();
            foreach (var check in script.Define.Conditions)
            {
                check.Execute(query);
                if (!(bool)query.GetObject("Result")) return false;
            }

            return script.Condition == null || (bool)LuaRuntime.Call(script.Condition, script.Table, query).Single();
        }

        internal static void Apply(this StoryEffectEntry script, StoryContext context)
        {
            foreach (var action in script.Define.Actions) action.Execute(context);
            if (script.Action != null) LuaRuntime.Call(script.Action, script.Table, context);
        }
    }
}
