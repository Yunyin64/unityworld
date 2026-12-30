-- 养血环
local card = setmetatable({}, { __index = CardBase })

function card:BuildAura(ctx)
    AddAuraStat(ctx, "Self", "QiXue", 1, "Flat")
end

return card
