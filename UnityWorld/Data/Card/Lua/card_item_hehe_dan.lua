-- 合和丹
local card = setmetatable({}, { __index = CardBase })

function card:ScanCondition(ctx)
    return HasDirectionalCard(ctx, "Neighbor", "Pill")
end

function card:Apply(ctx)
    Heal(ctx, "Self", 3)
end

return card
