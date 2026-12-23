-- 以伤为甲
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GainShield(ctx, "Self", 2 * CountDirectionalCards(ctx, "Adjacent", "Wound"))
end

return card
