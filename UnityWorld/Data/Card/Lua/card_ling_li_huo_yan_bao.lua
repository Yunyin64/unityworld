-- 炎爆术
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    local stacks = CountElementStacks(ctx, self.m_Owner, "Self", "Element_Buff_Huo")
    Attack(ctx, "Huo", "SheJi", 6 + stacks)
end

return card
