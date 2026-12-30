-- 覆岳
local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    Attack(ctx, "Tu", "Da", 14)
end

function card:Apply(ctx)
    AddNpcBuff(ctx, "Self", "Attack_Changed_Once", -5, -1, 0)
end

return card
