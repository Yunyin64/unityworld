-- 灵盾术。走通用获盾流程，保留增减盾效果。
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GainShield(ctx, "Self", 6)
end

return card
