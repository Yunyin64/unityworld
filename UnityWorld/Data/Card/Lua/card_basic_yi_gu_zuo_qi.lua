-- 一鼓作气
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Charge(ctx, "Self", 20)
end

return card
