-- 化煞术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    RemoveElementBuff(ctx, "Self", "None", true, 2)
end

return card
