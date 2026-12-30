-- 血肉为城
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GainShield(ctx, "Self", 15)
    AddElementBuff(ctx, "Self", "Jin", true, 2)
end

return card
