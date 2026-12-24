namespace UnityWorld.Game.Domain
{
    public partial class StageCard
    {
        /// <summary>为持有者的背包扫描充能。</summary>
        public void Charge(int Tick)
        {
            Owner.Backpack.Charge(Tick);
            Log($"背包充能基准进度 +{Math.Max(0, Tick)}");
        }

        /// <summary>向本场写入带卡牌标识的日志。</summary>
        public void Log(string msg)
        {
            if (Owner?.Scene != null) Owner.Scene.Trace(Owner, $"[Card|{DefineId}] {msg}");
            else Stage.Log($"[Card|{DisplayName}] {msg}");
        }
    }
}
