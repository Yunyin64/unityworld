-- 引焰术
local card = require("XuanSpells").Shot("Huo", 3)

-- 本次射击已锁定点数，强化留给下一次火系攻击。
function card:Apply(ctx)
    AddNpcBuff(ctx, "Self", "Huo_Changed_Once", 1, -1, 0)
end

return card
