-- 化生劫煞
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    self.m_Owner:RemoveModifier("Element_Debuff_Mu")
end

return card
