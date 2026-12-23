-- 长明灯
local card = setmetatable({}, { __index = CardBase })

function card:PreStart(ctx)
    GrantFreezeImmunityAura(ctx, "Adjacent", "FaShu")
end

return card
