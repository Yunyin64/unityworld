-- 护心丹
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GainShield(ctx, "Self", 2 + CountDirectionalCards(ctx, "Neighbor", "Accessory"))
end

return card
