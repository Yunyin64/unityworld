-- 镇魂符
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    Stun(ctx, "Target", 5)
end

return card
