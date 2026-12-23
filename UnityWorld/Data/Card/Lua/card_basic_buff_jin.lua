-- 锐意术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    AddElementBuff(ctx, "Self", "Jin", false, 1)
end

return card
