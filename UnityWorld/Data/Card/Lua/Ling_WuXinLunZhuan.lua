-- 常规转化在战斗和闭关中都能发动。
local card = setmetatable({}, { __index = CardBase })

function card:Apply(ctx)
    GenerateMana(ctx, "Self", "None", 5)
end

-- 自己与其他卡生成的灵元都算。用本功法的上下文发放，保留生成卡作为触发来源。
function card:OnManaGenerated(event)
    if event.Caster ~= self.m_Owner or not self.m_Self:IsMainCard() then return end
    local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
    GainCultivation(ctx, "Self", event:GetObject("GeneratedCount") * 2)
end

return card
