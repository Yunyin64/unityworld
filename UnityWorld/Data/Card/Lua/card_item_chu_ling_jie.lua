-- 储灵戒
local card = setmetatable({}, { __index = CardBase })

function card:BuildAura(ctx)
    AddAuraStat(ctx, "Self", "MpMax", 5, "Flat")
end

return card
