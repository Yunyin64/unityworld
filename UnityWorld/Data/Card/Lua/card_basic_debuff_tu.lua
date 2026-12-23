-- 石化术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    AddElementBuff(ctx, "Target", "Tu", true, 1)
end

return card
