-- 箭囊
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    RefillAmmo(ctx, "Adjacent", 1)
end

return card
