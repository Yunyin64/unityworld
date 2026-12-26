-- 咬
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    local equipment = self.m_Self:GetEquipData()
    local attack = equipment:GetObject("Attack") or 0
    Attack(ctx, "Tu", "Ci", attack)
end

-- 随招式结算附加出血，拼点阶段只计算攻击点数。
function card:Apply(ctx)
    AddElementBuff(ctx, "Target", "Jin", true, 1)
end

return card
