namespace UnityWorld.Game.Save;

internal enum SaveTableMode
{
    Automatic,
    Manual,
    Derived
}

// 只标出管理器的例外项。Manual 先以同名记录单独提交，Derived 在恢复时由其他数据重建。
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
internal sealed class SaveTableAttribute(SaveTableMode mode) : Attribute
{
    internal SaveTableMode Mode => mode;
}
