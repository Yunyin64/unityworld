-- 散元术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    RemoveElementBuff(ctx, "Target", "None", false, 2)
end

return card
