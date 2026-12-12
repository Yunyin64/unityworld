local card = setmetatable({}, { __index = CardBase })

function card:Contest(ctx)
    local power = self.m_Owner:GetMp() <= 10 and 9 or 4
    Attack(ctx, "Huo", "SheJi", power)
end

return card
