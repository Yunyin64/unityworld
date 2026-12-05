-- 双鱼佩
local card = setmetatable({}, { __index = CardBase })

function card:ScanCondition(ctx)
    return HasDirectionalCard(ctx, "Neighbor", "Accessory")
end

function card:Apply(ctx)
    GainShield(ctx, "Self", 3)
end

return card
