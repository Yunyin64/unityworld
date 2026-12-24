namespace UnityWorld.Game.Domain
{
    /// <summary>局内角色、卡牌和修正器的共同生命周期。</summary>
    public interface IStageEntity
    {
        /// <summary>准备局内数据和开场前状态</summary>
        public void PreStart();
        /// <summary>执行实体的开场逻辑</summary>
        public void Start();
        /// <summary>执行实体的单个自然时步</summary>
        public void Tick();
        /// <summary>执行实体的运转结束逻辑</summary>
        public void End();
        /// <summary>清理实体持有的局内资源</summary>
        public void Cleanup();
        /// <summary>记录实体在本场中的消息</summary>
        public void Log(string msg);
        /// <summary>按名称记录的局内时步计数</summary>
        public Dictionary<string, float> Ticks { get; set; }

        /// <summary>所属场景引用，由场景初始化时赋值</summary>
        public Stage Scene { get; set; }
    }
}
