namespace UnityWorld.Game.Save;

// 只有管理器直接持有的系统表参与发现，Data 的类型本身不代表归档资格。
internal interface ISaveTable
{
    void Write(string manager, string member, IReadOnlySet<int>? ids);
    object Read(string manager, string member, IReadOnlySet<int>? requiredIds);
}
