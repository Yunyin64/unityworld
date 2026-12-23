-- 神行丹
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Haste(ctx, "Self", 30)
end

return card
