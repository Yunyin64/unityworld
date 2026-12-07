local buff = setmetatable({}, { __index = BuffBase })

-- 每次属性查询遍历当前场上的来源卡，卡牌根据自己的激活状态和选区返回本次贡献。
local function sumField(owner, hook, caller)
    local cards = owner:GetField()
    local total = 0
    for i = 0, cards.Count - 1 do
        local source = cards[i].env
        if source and source[hook] then
            total = total + source[hook](source, caller)
        end
    end
    return total
end

function buff:OnModifierStatTiPo(caller)
    return sumField(self.m_Owner, "OnModifierStatTiPo", caller)
end

-- 同一装备定义可以有多件。用持有者与父卡实例匹配本次查询，不会把同名的另一把剑也加上。
local function matchesCards(equipment, cards)
    for i = 0, cards.Count - 1 do
        local card = cards[i]
        if card.Owner == equipment.owner and card.Id == equipment.parentCardId then return true end
    end
    return false
end

function buff:OnModifierStatEquipmentAttack(query)
    local equipment = {
        owner = query:GetObject("Owner"),
        parentCardId = query:GetObject("ParentCardId"),
        definition = query:GetObject("EquipmentDefine"),
        matchesCards = matchesCards
    }
    return sumField(self.m_Owner, "OnModifierStatEquipmentAttack", equipment)
end

return buff
