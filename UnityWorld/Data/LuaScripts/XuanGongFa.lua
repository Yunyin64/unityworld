-- 五本玄字诀共用计分规则。每本书、每次入场都创建独立的卡脚本表。
local pointsPerSpell = 1 -- 暂定，修炼速度倍率前

return function(elementName)
    local element = BaseElementType[elementName]
    local card = setmetatable({}, { __index = CardBase })

    function card:OnRoundStart(event)
        if event.Caster ~= self.m_Owner then return end
        local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
        AddElementBuff(ctx, "Self", elementName, false, 1)
    end

    function card:OnUse(event)
        if event.Caster ~= self.m_Owner or not self.m_Self:IsMainCard() then return end
        local spell = event.SourceCard
        -- 认法术配置费用推导出的五行，任意费用实际支付的颜色不改变归属。
        if not spell.IsFaShu or spell:GetElementType().Kind ~= element then return end
        local ctx = event:CreateContextFromCard(self.m_Self, event.Scene)
        GainCultivation(ctx, "Self", pointsPerSpell)
    end

    return card
end
