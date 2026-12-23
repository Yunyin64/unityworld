-- 载德术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    AddElementBuff(ctx, "Self", "Tu", false, 1)
end

return card
