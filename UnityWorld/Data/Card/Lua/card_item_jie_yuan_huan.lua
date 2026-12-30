-- 结缘环
local card = setmetatable({}, { __index = CardBase })

function card:BuildAura(ctx)
    AddAuraStat(ctx, "Self", "JiYuan", 1, "Flat")
end

return card
