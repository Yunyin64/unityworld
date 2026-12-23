-- 燃血化灵
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    SelfDamage(ctx, "Self", 2)
    RecoverMP(ctx, "Self", 3)
end

return card
