using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>命运玩法管理器，负责 NPC 命盘的生成与调用。</summary>
    public sealed class FateMgr : IGameplayMgrBase
    {
        /// <summary>管理器名称。</summary>
        public string Name => nameof(FateMgr);

        /// <summary>管理器职责说明。</summary>
        public string Desc => "命运玩法管理器";

        /// <summary>独立初始化入口。</summary>
        public void Init() { }

        /// <summary>世界初始化完成后的启动入口。</summary>
        public void Begin() { }

        /// <summary>世界时步入口。</summary>
        public void Tick(float deltaTime) { }

        /// <summary>帧更新入口。</summary>
        public void Update() { }

        /// <summary>渲染更新入口。</summary>
        public void Render(float dt) { }

        /// <summary>玩法结束入口。</summary>
        public void End() { }

        /// <summary>输出管理器名称和职责。</summary>
        public void Log() => LogMgr.Instance?.Dbg("[{0}] {1}", Name, Desc);
    }
}
