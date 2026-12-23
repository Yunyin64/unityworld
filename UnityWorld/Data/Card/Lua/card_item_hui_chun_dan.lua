-- 回春丹
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Heal(ctx, "Self", 5)
end

return card
