-- 五气朝元
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    RecoverMP(ctx, "Self", 9)
    Haste(ctx, "Self", 10)
end

return card
