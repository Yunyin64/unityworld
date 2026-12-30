-- 凝神环
local card = setmetatable({}, { __index = CardBase })

function card:BuildAura(ctx)
    AddAuraStat(ctx, "Self", "ShenShi", 1, "Flat")
end

return card
