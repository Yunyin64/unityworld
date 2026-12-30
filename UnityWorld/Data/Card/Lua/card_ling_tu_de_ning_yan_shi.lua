-- 凝岩矢
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    Attack(ctx, "Tu", "SheJi", 8)
end

function card:Apply(ctx)
    AddElementBuff(ctx, "Self", "Tu", true, 1)
end

return card
