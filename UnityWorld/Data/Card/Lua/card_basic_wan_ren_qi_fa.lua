-- 万刃齐发
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    local count = CountDirectionalCards(ctx, "Adjacent", "GongFa")
    if count > 0 then AddNpcBuff(ctx, "Self", "Attack_Changed_Once", count * 2, -1, 0) end
end

return card
