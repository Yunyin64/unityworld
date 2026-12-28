-- 追焰术
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    local burning = CountElementStacks(ctx, self.m_Owner, "Target", "Element_Debuff_Huo") > 0
    Attack(ctx, "Huo", "SheJi", burning and 9 or 3)
end

return card
