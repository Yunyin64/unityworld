-- 流火术
local card = require("XuanSpells").Shot("Huo", 7)

function card:Apply(ctx)
    Haste(ctx, "Self", 20)
end

return card
