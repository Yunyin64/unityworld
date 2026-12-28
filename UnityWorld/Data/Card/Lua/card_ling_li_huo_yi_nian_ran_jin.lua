-- 一念燃尽
local card = setmetatable({}, { __index = CardBase })

function card:ScanCondition(ctx)
    return CountElementStacks(ctx, self.m_Owner, "Self", "Element_Buff_Huo") > 0
end

function card:Apply(ctx)
    local spent = ConsumeElementStacks(ctx, self.m_Owner, "Element_Buff_Huo", 99, false)
    Haste(ctx, "Self", spent * 20)
end

return card
