


/// <summary>卡牌相对于初始形状的顺时针旋转。</summary>
public enum BackpackRotation
{
    /// <summary>沿用形状的原始方向。</summary>
    None = 0,

    /// <summary>顺时针旋转 60 度。</summary>
    Clockwise60 = 1,

    /// <summary>顺时针旋转 120 度。</summary>
    Clockwise120 = 2,

    /// <summary>顺时针旋转 180 度。</summary>
    Clockwise180 = 3,

    /// <summary>顺时针旋转 240 度。</summary>
    Clockwise240 = 4,

    /// <summary>顺时针旋转 300 度。</summary>
    Clockwise300 = 5,
}

/// <summary>出战主功法的扫法。零值留给未配置的定义，不能进战。</summary>
public enum BackpackScanMode
{
    /// <summary>从上到下逐行扫描。</summary>
    TopDown = 1,
    /// <summary>从左到右逐列扫描。</summary>
    LeftToRight = 2,
    /// <summary>先扫功法本体，再围绕指定格顺时针扩圈。</summary>
    Outward = 3
}

public enum PracticePath
{
    None,
    Wu,
    Ling,
    Hun
}
public enum CultivationPointType
{
    Card,
    Modifier,
    BehaviorCard,
    Story,
    /// <summary>按节点标签匹配卡牌并抽取奖励。</summary>
    CardDraw
}
public enum ContestType
{
    Zhan,
    Da,
    Ci,
    SheJi,
    Block,
    Parry,
    Dodge
}

public enum DamageType
{
    None,
    Zhan,
    Da,
    Ci,
    SheJi,
}

public enum BehaviorStoryTrigger
{
    OnStart,
    OnEnd,
    OnInterrupt,
    OnTimer,
    OnTick
}


    /// <summary>
    /// 元素类型：决定伤害触发的元素反应
    /// </summary>
    public enum BaseElementType
    {
        /// <summary>无元素</summary>
        None,

        /// <summary>火元素</summary>
        Huo,

        /// <summary>水元素</summary>
        Shui,

        /// <summary>金元素</summary>
        Jin,

        /// <summary>木元素</summary>
        Mu,

        /// <summary>土元素</summary>
        Tu,
        /// <summary>拓展元素</summary>
        Extra,
    }

    /// <summary>
    /// Tag 匹配类型
    /// </summary>
    public enum TagMatchType
    {
        /// <summary>严格匹配：候选必须包含 query 的所有 Tag</summary>
        Strict,
        /// <summary>包含匹配：候选覆盖 query Tag 的比例越高权重越大</summary>
        Include,
        /// <summary>权重匹配：基于 Jaccard 相似度（推荐）</summary>
        Weighted,
        /// <summary>自由匹配：不受 query Tag 约束</summary>
        Free,
    }

    // ══════════════════════════════════════════════════════════
    //  战斗相关枚举
    // ══════════════════════════════════════════════════════════

    /// <summary>
    /// 战斗结束条件类型
    /// </summary>
    public enum CombatEndReason
    {
        /// <summary>战斗尚未结束</summary>
        None,

        /// <summary>某一方全员阵亡</summary>
        AllDefeated,

        /// <summary>达到最大回合数上限</summary>
        TurnLimitReached,

        /// <summary>某方主动投降</summary>
        Surrender,

        /// <summary>某方成功逃跑</summary>
        Escaped,

        /// <summary>特殊事件触发（剧情/条件达成）</summary>
        SpecialCondition,
    }

    /// <summary>
    /// 战斗参与方阵营标识
    /// </summary>
    public enum CombatTeam
    {
        /// <summary>未分配阵营</summary>
        None,
        TeamA,
        TeamB,
        TeamC,
        TeamD,
    }


    /// <summary>
    /// 战斗胜负结果（从某一方视角）
    /// </summary>
    public enum CombatOutcome
    {
        /// <summary>胜利</summary>
        Victory,

        /// <summary>失败</summary>
        Defeat,

        /// <summary>平局（回合上限/双亡等）</summary>
        Draw,

        /// <summary>逃跑（不算胜负）</summary>
        Escaped,
    }

    /// <summary>
    /// 属性修正类型
    /// </summary>
   

/// <summary>事件广播的 Scope 层级（游戏内有限实体类型，按需扩展枚举值）</summary>
public enum Scope
{
    /// <summary>全局层：任何监听者均可收到</summary>
    Global,
    /// <summary>NPC 层：只广播到指定 NPC 身上的监听者</summary>
    Npc,
    /// <summary>地块层：只广播到指定 Tile 身上的监听者</summary>
    Tile,
    /// <summary>位面层：只广播到指定 Plane 身上的监听者</summary>
    Plane,
    Card,
    CombatCard,
    CombatNpc 
}


// ══════════════════════════════════════════════════════════
//  叙事系统相关枚举
// ══════════════════════════════════════════════════════════

/// <summary>
/// 故事触发来源（天地人三池）
/// </summary>
public enum StoryPoolSource
{
    /// <summary>天：宿命池（时间到达触发）</summary>
    Fate,
    /// <summary>地：劫缘池（周期性权重随机触发）</summary>
    Karma,
    /// <summary>人：抉择池（个体主动使用 BehaviorCard 触发）</summary>
    Will,
}

/// <summary>
/// StoryCondition 判断目标类型
/// </summary>
public enum StoryConditionTargetType
{
    /// <summary>NPC 属性值（Stat）</summary>
    NpcStat,
    /// <summary>NPC 是否拥有某 Tag</summary>
    NpcTag,
    /// <summary>NPC 是否拥有某 Trait</summary>
    NpcTrait,
    /// <summary>区域五行元气浓度</summary>
    AuraElement,
    /// <summary>游戏世界时间</summary>
    WorldTime,
    /// <summary>NPC 关系值</summary>
    Relation,
}

/// <summary>
/// StoryCondition 比较运算符
/// </summary>
public enum StoryConditionOperator
{
    /// <summary>大于</summary>
    GreaterThan,
    /// <summary>小于</summary>
    LessThan,
    /// <summary>等于</summary>
    Equal,
    /// <summary>不等于</summary>
    NotEqual,
    /// <summary>大于等于</summary>
    GreaterThanOrEqual,
    /// <summary>小于等于</summary>
    LessThanOrEqual,
    /// <summary>包含（用于 Tag/Trait 检查）</summary>
    Contains,
    /// <summary>不包含</summary>
    NotContains,
}


            /// <summary>六十甲子，按甲子到癸亥排列，甲子的序号为 0。</summary>
            public enum GanZhi
            {
                /// <summary>甲子。</summary>
                JiaZi = 0,

                /// <summary>乙丑。</summary>
                YiChou = 1,

                /// <summary>丙寅。</summary>
                BingYin = 2,

                /// <summary>丁卯。</summary>
                DingMao = 3,

                /// <summary>戊辰。</summary>
                WuChen = 4,

                /// <summary>己巳。</summary>
                JiSi = 5,

                /// <summary>庚午。</summary>
                GengWu = 6,

                /// <summary>辛未。</summary>
                XinWei = 7,

                /// <summary>壬申。</summary>
                RenShen = 8,

                /// <summary>癸酉。</summary>
                GuiYou = 9,

                /// <summary>甲戌。</summary>
                JiaXu = 10,

                /// <summary>乙亥。</summary>
                YiHai = 11,

                /// <summary>丙子。</summary>
                BingZi = 12,

                /// <summary>丁丑。</summary>
                DingChou = 13,

                /// <summary>戊寅。</summary>
                WuYin = 14,

                /// <summary>己卯。</summary>
                JiMao = 15,

                /// <summary>庚辰。</summary>
                GengChen = 16,

                /// <summary>辛巳。</summary>
                XinSi = 17,

                /// <summary>壬午。</summary>
                RenWu = 18,

                /// <summary>癸未。</summary>
                GuiWei = 19,

                /// <summary>甲申。</summary>
                JiaShen = 20,

                /// <summary>乙酉。</summary>
                YiYou = 21,

                /// <summary>丙戌。</summary>
                BingXu = 22,

                /// <summary>丁亥。</summary>
                DingHai = 23,

                /// <summary>戊子。</summary>
                WuZi = 24,

                /// <summary>己丑。</summary>
                JiChou = 25,

                /// <summary>庚寅。</summary>
                GengYin = 26,

                /// <summary>辛卯。</summary>
                XinMao = 27,

                /// <summary>壬辰。</summary>
                RenChen = 28,

                /// <summary>癸巳。</summary>
                GuiSi = 29,

                /// <summary>甲午。</summary>
                JiaWu = 30,

                /// <summary>乙未。</summary>
                YiWei = 31,

                /// <summary>丙申。</summary>
                BingShen = 32,

                /// <summary>丁酉。</summary>
                DingYou = 33,

                /// <summary>戊戌。</summary>
                WuXu = 34,

                /// <summary>己亥。</summary>
                JiHai = 35,

                /// <summary>庚子。</summary>
                GengZi = 36,

                /// <summary>辛丑。</summary>
                XinChou = 37,

                /// <summary>壬寅。</summary>
                RenYin = 38,

                /// <summary>癸卯。</summary>
                GuiMao = 39,

                /// <summary>甲辰。</summary>
                JiaChen = 40,

                /// <summary>乙巳。</summary>
                YiSi = 41,

                /// <summary>丙午。</summary>
                BingWu = 42,

                /// <summary>丁未。</summary>
                DingWei = 43,

                /// <summary>戊申。</summary>
                WuShen = 44,

                /// <summary>己酉。</summary>
                JiYou = 45,

                /// <summary>庚戌。</summary>
                GengXu = 46,

                /// <summary>辛亥。</summary>
                XinHai = 47,

                /// <summary>壬子。</summary>
                RenZi = 48,

                /// <summary>癸丑。</summary>
                GuiChou = 49,

                /// <summary>甲寅。</summary>
                JiaYin = 50,

                /// <summary>乙卯。</summary>
                YiMao = 51,

                /// <summary>丙辰。</summary>
                BingChen = 52,

                /// <summary>丁巳。</summary>
                DingSi = 53,

                /// <summary>戊午。</summary>
                WuWu = 54,

                /// <summary>己未。</summary>
                JiWei = 55,

                /// <summary>庚申。</summary>
                GengShen = 56,

                /// <summary>辛酉。</summary>
                XinYou = 57,

                /// <summary>壬戌。</summary>
                RenXu = 58,

                /// <summary>癸亥。</summary>
                GuiHai = 59,
            }

/// <summary>三十纳音。序号依次对应六十甲子相邻的两组干支。</summary>
public enum NaYin
{
    /// <summary>海中金（甲子、乙丑）。</summary>
    HaiZhongJin = 0,

    /// <summary>炉中火（丙寅、丁卯）。</summary>
    LuZhongHuo = 1,

    /// <summary>大林木（戊辰、己巳）。</summary>
    DaLinMu = 2,

    /// <summary>路旁土（庚午、辛未）。</summary>
    LuPangTu = 3,

    /// <summary>剑锋金（壬申、癸酉）。</summary>
    JianFengJin = 4,

    /// <summary>山头火（甲戌、乙亥）。</summary>
    ShanTouHuo = 5,

    /// <summary>涧下水（丙子、丁丑）。</summary>
    JianXiaShui = 6,

    /// <summary>城头土（戊寅、己卯）。</summary>
    ChengTouTu = 7,

    /// <summary>白蜡金（庚辰、辛巳）。</summary>
    BaiLaJin = 8,

    /// <summary>杨柳木（壬午、癸未）。</summary>
    YangLiuMu = 9,

    /// <summary>泉中水（甲申、乙酉）。</summary>
    QuanZhongShui = 10,

    /// <summary>屋上土（丙戌、丁亥）。</summary>
    WuShangTu = 11,

    /// <summary>霹雳火（戊子、己丑）。</summary>
    PiLiHuo = 12,

    /// <summary>松柏木（庚寅、辛卯）。</summary>
    SongBaiMu = 13,

    /// <summary>长流水（壬辰、癸巳）。</summary>
    ChangLiuShui = 14,

    /// <summary>沙中金（甲午、乙未）。</summary>
    ShaZhongJin = 15,

    /// <summary>山下火（丙申、丁酉）。</summary>
    ShanXiaHuo = 16,

    /// <summary>平地木（戊戌、己亥）。</summary>
    PingDiMu = 17,

    /// <summary>壁上土（庚子、辛丑）。</summary>
    BiShangTu = 18,

    /// <summary>金箔金（壬寅、癸卯）。</summary>
    JinBoJin = 19,

    /// <summary>覆灯火（甲辰、乙巳）。</summary>
    FuDengHuo = 20,

    /// <summary>天河水（丙午、丁未）。</summary>
    TianHeShui = 21,

    /// <summary>大驿土（戊申、己酉）。</summary>
    DaYiTu = 22,

    /// <summary>钗钏金（庚戌、辛亥）。</summary>
    ChaiChuanJin = 23,

    /// <summary>桑柘木（壬子、癸丑）。</summary>
    SangZheMu = 24,

    /// <summary>大溪水（甲寅、乙卯）。</summary>
    DaXiShui = 25,

    /// <summary>沙中土（丙辰、丁巳）。</summary>
    ShaZhongTu = 26,

    /// <summary>天上火（戊午、己未）。</summary>
    TianShangHuo = 27,

    /// <summary>石榴木（庚申、辛酉）。</summary>
    ShiLiuMu = 28,

    /// <summary>大海水（壬戌、癸亥）。</summary>
    DaHaiShui = 29,
}
