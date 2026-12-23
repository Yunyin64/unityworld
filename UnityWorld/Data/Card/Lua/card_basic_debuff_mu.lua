-- 中毒术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    AddElementBuff(ctx, "Target", "Mu", true, 1)
end

return card
