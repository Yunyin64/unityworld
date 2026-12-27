using System.Text.Json.Serialization;
using UnityWorld.Core;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// 物品静态定义：描述一个物品的模板数据
    /// </summary>
    public class ItemDefine : DefineBase
    {
        /// <summary>战外服用一份延寿丹增加的寿数周数，普通物品为零。</summary>
        public int ExtensionWeeks { get; set; }
    }
}
