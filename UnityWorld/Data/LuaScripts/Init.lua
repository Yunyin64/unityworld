-- ══════════════════════════════════════════════════════════════
-- Init.lua
-- 全局初始化：定义 CardBase 元表和 API 包装函数
-- 由 LuaMgr.Init() 加载，卡牌脚本可直接使用这里定义的全局变量
-- ══════════════════════════════════════════════════════════════

-- ── C# 侧已注入全局变量：LuaMgr, KeywordMgr, LogMgr, API ────────────────

-- ── 加载同级 Lua 模块 ──────────────────────────────────────
local scopes = {"Global", "Npc", "Tile", "Plane", "Card", "StageCard", "StageNpc"}
local types  = {"Action", "Aura", "Condition", "Contest", "Scope"}

for _, scope in ipairs(scopes) do
    for _, apiType in ipairs(types) do
        local mod = scope .. "_" .. apiType
        local ok, err = pcall(require, mod)
    end
end

-- ── CardBase 元表 ────────────────────────────────────────────
CardBase = {}
BuffBase = {}

-- 组合素材共用的手写函数，独立于自动导出的基础 API。
require("TcaAura")

-- 统一读取卡自身装备或招式绑定的父装备。保留招式脚本的返回顺序。
function CardBase:GetEquip()
    local equip = self.m_Self:GetEquipData()
    local name = equip:GetStringValue("DisplayName", "")
    local attack = equip:GetValue("Attack", 0)
    local defend = equip:GetValue("Defend", 0)
    local speed = equip:GetValue("Speed", 0)
    local amount = equip:GetValue("Amount", 0)
    local element = equip:GetStringValue("Element", "Wu")
    return name, attack, defend, speed, amount, element
end

-- 末格扫描只检查目标是否存在，随机抽取留给正式发动的疗伤动作。
function CardBase:HasWoundOfSize(size)
    local field = self.m_Owner:GetField()
    for i = 0, field.Count - 1 do
        local card = field[i]
        if card.IsWound and card:GetSize() == size then return true end
    end
    return false
end

-- 查询当前六向共边。使用独立上下文，保留原事件的来源、位移方向和已选目标。
function CardBase:IsAdjacentTo(ctx, target)
    local query = ctx:CreateContextFromCard(self.m_Self, ctx.Scene)
    local neighbors = SelectDirectionalCards(query, "Adjacent", "Any")
    for i = 0, neighbors.Count - 1 do
        if neighbors[i] == target then return true end
    end
    return false
end

-- ── KeywordBase 元表 ─────────────────────────────────────────
KeywordBase = {}
function KeywordBase.CheckCondition(card)
    return false
end


-- 末格的主词检查与实际支付共用卡上的费用关键词。费用函数独立于战斗事件表。
local function visitScanCosts(card, operation)
    local names = card:GetKeywords()
    for i = 0, names.Count - 1 do
        local keyword = KeywordMgr:GetKeyword(names[i])
        local cost = keyword and keyword.ScanCost
        local handler = cost and cost[operation]
        if handler and handler(card) == false then return false end
    end
    return true
end

function KeywordBase.CanPayScanCosts(card)
    return visitScanCosts(card, "CanPay")
end

function KeywordBase.PayScanCosts(card)
    visitScanCosts(card, "Pay")
end

--- 全局日志快捷函数
Log = function(msg)
    LogMgr:Dbg("[Lua] {0}", tostring(msg))
end
