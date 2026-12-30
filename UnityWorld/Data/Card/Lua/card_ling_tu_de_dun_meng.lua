-- 盾猛。提交打击时锁定基础点数，后续扣盾不改变这次出招。
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    local shield = ReadStageResource(ctx, self.m_Owner, "Self", "Shield", "Current")
    Attack(ctx, "Tu", "Da", shield)
end

return card
