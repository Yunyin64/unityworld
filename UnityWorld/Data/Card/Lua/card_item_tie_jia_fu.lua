-- 铁甲符
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    AddArmor(ctx, "Self", 4)
end

return card
