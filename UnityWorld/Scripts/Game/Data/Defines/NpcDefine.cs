using UnityWorld.Game.Domain;
using UnityWorld.Core;
using System.Text.Json.Serialization;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// 功法初始化条目：描述 NPC 出生时携带的功法及修炼进度
    /// </summary>
    public struct InitGongFaEntry
    {
        /// <summary>可选的 1 起始位置条目序号，用于同定义实例绑定。</summary>
        public int? PlacementIndex { get; set; }
        /// <summary>功法定义ID（对应 CultivationDefine.ID）</summary>
        public string DefineId { get; set; }

        /// <summary>初始修炼点数（决定已解锁哪些节点子卡）</summary>
        public int CurrentPoint { get; set; }
    }

    /// <summary>
    /// 装备初始化条目：描述 NPC 出生时携带的装备（Card + Equip 绑定）
    /// </summary>
    public struct InitEquipEntry
    {
        /// <summary>可选的 1 起始位置条目序号；重复 CardID 时必须指定。</summary>
        public int? PlacementIndex { get; set; }
        /// <summary>装备卡定义ID（对应 CardDefine.ID，作为法宝/武器卡）</summary>
        public string CardID { get; set; }

        /// <summary>装备模板ID（对应 EquipDefine.ID，提供攻防数值和招式列表）</summary>
        public string EquipID { get; set; }
    }

    public sealed class InitCardPlacement
    {
        public string Key { get; set; } = "";
        public BackpackPosition? Value { get; set; }
        /// <summary>此摆放相对于初始形状的朝向，缺省为不旋转。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public BackpackRotation Rotation { get; set; }
        /// <summary>显式招式的父装备条目序号，1 起始；不会自动生成招式。</summary>
        public int? ParentPlacementIndex { get; set; }
    }

    /// <summary>NPC 模板中用来恢复所有本命物和原主包的布局信息。</summary>
    public sealed class VitalItemLayout
    {
        /// <summary>本命物对应的 InitCardPlacements 条目编号，从 1 起。</summary>
        public List<int> PlacementIndices { get; set; } = [];

        /// <summary>原主包在合成背包内的公开坐标，从 (1,1) 起。</summary>
        public BackpackPosition MainBackpackOrigin { get; set; } = new(1, 1);
    }

    /// <summary>
    /// NPC 定义/配置模板（由策划配置，用于批量创建同类 NPC）
    /// 模板只描述 NPC 在生成时的初始属性范围，运行时由 NpcMgr 随机化
    /// </summary>
    public class NpcDefine:DefineBase
    {
        /// <summary>独立入世的选址条件。固定成员按所在组织的布局另行安排。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public InitialPlacement? InitialPlacement { get; set; }

        /// <summary>未指定战斗构筑，可按人物资料直接入世。</summary>
        [JsonIgnore]
        public bool IsEmptyLoadout => string.IsNullOrEmpty(MainGongFaId) && InitCardPlacements is { Count: 0 } &&
            InitGongFa is { Count: 0 } && InitEquip is { Count: 0 } && VitalItemLayout == null;

        public string Surname { get; set; } = "";
        public string GivenName { get; set; } = "";
        public string DaoTitle { get; set; } = "";
        public NpcTypes.Gender Gender { get; set; } = NpcTypes.Gender.Male;
        /// <summary>NPC 种族</summary>
        public NpcTypes.NpcType NpcType { get; set; } = NpcTypes.NpcType.Human;

        /// <summary>逐槽填写相对资源地址和可选染色，缺项在出生或预览时补全。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, string>? Appearance { get; set; }

        /// <summary>初始年龄（单位：年）</summary>
        public float InitAge { get; set; } = 18f;

        /// <summary>出生时所在的境界定义 ID。留空表示未入境，不随背包道途变化。</summary>
        public string InitRealmId { get; set; } = "";

        /// <summary>
        /// NPC 出生时携带的初始 Trait 列表（对应 TraitDefine.Id）。
        /// 这是模板默认值，运行时可通过 NpcSystemTrait 动态增减。
        /// </summary>
        public string[] InitialTraits { get; set; } = [];

        public string MainGongFaId { get; set; } = "";
        public List<InitCardPlacement> InitCardPlacements { get; set; } = [];
        /// <summary>本命物条目和原主包原点。普通模板可以省略。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public VitalItemLayout? VitalItemLayout { get; set; }

        public Dictionary<string,int> InitStat  { get; set; } = new();

        /// <summary>
        /// NPC 出生时携带的初始功法列表（对应 CultivationDefine.ID + 修炼进度）。
        /// 会在 OnEntityBorn 时通过 CultivationMgr.AddCultivation 装配，自动解锁子卡。
        /// </summary>
        public List<InitGongFaEntry> InitGongFa { get; set; } = [];

        /// <summary>
        /// NPC 出生时携带的初始装备列表（CardID + EquipID 绑定）。
        /// 会在 OnEntityBorn 时通过 GainEquip 创建装备卡并自动装备。
        /// </summary>
        public List<InitEquipEntry> InitEquip { get; set; } = [];
    }
}
