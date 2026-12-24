using UnityWorld.Core;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// 局内角色的修正定义管理器
    /// </summary>
    public class StageNpcModifierDefineMgr : DefineMgrBase<StageNpcModifierDefine>
    {
        /// <summary>本次数据加载使用的局内修正定义管理器。</summary>
        public static StageNpcModifierDefineMgr Instance { get; private set; }

        /// <summary>从指定的内容目录加载角色修正定义。</summary>
        public StageNpcModifierDefineMgr(string path) : base(path)
        {
            Instance = this;
        }

        /// <summary>按定义 ID 查询，不存在时记录警告并返回 null。</summary>
        public new StageNpcModifierDefine Get(string id)
        {
            var result = base.Get(id);
            if (result == null)
                LogMgr.Instance.Warn("[StageNpcModifierDefineMgr] Define不存在:{0}", id);
            return result;
        }
    }
}
