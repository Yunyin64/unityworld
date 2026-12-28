-- 连击只改变本次攻击的段数，双方改完基础伤害后再逐段结算。
local keyword = setmetatable({}, { __index = KeywordBase })

local function addHit(ctx)
    local contest = ctx:GetObject("ContestData")
    contest.DamageCount = contest.DamageCount + 1
end

function keyword.OnStraight(card, ctx)
    if ctx.SourceCard == card then addHit(ctx) end
end

function keyword.OnResolveContest(card, ctx)
    if ctx:GetObject("IsWinner") and ctx:GetObject("WinnerIsAttack") then addHit(ctx) end
end

return keyword
