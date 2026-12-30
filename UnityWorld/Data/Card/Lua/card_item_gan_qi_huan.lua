-- 感气环
local card = setmetatable({}, { __index = CardBase })

function card:BuildAura(ctx)
    AddAuraStat(ctx, "Self", "QiGan", 1, "Flat")
end

return card
