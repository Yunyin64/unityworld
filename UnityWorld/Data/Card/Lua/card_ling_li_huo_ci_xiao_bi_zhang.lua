-- 此消彼长
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    -- 从持有者读取整场累计，先前消耗的心火仍计入交换。
    local gained = self.m_Owner.Flags:GetLong("TotalHuoGained")
    if gained < 3 then Haste(ctx, "Self", (3 - gained) * 10) end
    if gained > 0 then Slow(ctx, "Target", gained * 10) end
end

return card
