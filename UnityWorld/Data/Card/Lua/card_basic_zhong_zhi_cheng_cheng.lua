-- 众志成城
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    local count = CountDirectionalCards(ctx, "Adjacent", "GongFa")
    if count > 0 then GainShield(ctx, "Self", count * 2) end
end

return card
