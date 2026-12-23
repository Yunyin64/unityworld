-- 清心丹
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    RemoveElementBuff(ctx, "Self", "None", true, 5)
end

return card
