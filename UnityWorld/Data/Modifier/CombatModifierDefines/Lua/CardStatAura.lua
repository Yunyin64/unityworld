local buff = setmetatable({}, { __index = BuffBase })

-- 属性和装备读取都在此汇总，卡牌脚本按读取对象决定贡献。
function buff:OnModifierStat(reader, statId, equipmentId)
    return self.m_Owner:ReadCardAuraStat(reader, statId, equipmentId)
end

return buff
