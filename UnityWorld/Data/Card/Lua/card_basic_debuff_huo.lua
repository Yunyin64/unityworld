-- 灼烧术
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    AddElementBuff(ctx, "Target", "Huo", true, 1)
end

return card
