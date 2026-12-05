-- 每次成功主动发动使用一份物品。实际扣份及变化事件由卡实例统一提交。
local Consume = setmetatable({}, { __index = KeywordBase })

Consume.ScanCost = {}

function Consume.ScanCost.CanPay(card)
    return card.HasConsume and card.ConsumeStack > 0
end

function Consume.ScanCost.Pay(card)
    card:TryConsume()
end

-- 正式战果提交时移除用完的普通物品堆，战斗内仍保留这张卡。
function Consume.OnCollectSettlement(card, ctx)
    if card:GetStack() == 0 and card.IsItemCard and not card.IsEquipCard and not card.IsGongFaCard then
        ctx:Set("RemoveFromInventory", true)
    end
end

return Consume
