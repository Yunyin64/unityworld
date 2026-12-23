-- 心火术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    AddElementBuff(ctx, "Self", "Huo", false, 1)
end

return card
