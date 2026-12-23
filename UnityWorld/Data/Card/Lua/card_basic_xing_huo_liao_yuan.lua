-- 星火燎原
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    local count = CountBackpackMana(ctx, "Mu")
    if count > 0 then AddElementBuff(ctx, "Target", "Huo", true, count) end
end

return card
