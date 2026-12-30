-- 厚生术。直接提高上限，气血和当前 HP 均不变。
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    AddElementBuff(ctx, "Self", "Tu", false, 1)
    AddStatBuff(ctx, "Self", "HpMax", 2, "Flat", "", false)
end

return card
