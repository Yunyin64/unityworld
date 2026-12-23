-- 浩瀚术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    AddElementBuff(ctx, "Self", "Shui", false, 1)
end

return card
