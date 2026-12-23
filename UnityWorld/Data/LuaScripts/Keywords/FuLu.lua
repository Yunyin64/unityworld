-- 符箓只在开战时结算。单卡只写 Apply，重新部署不会重放开场。
local FuLu = setmetatable({}, { __index = KeywordBase })

function FuLu.OnBattleStart(card, event)
    card:Apply()
    Recall(event:CreateContextFromCard(card, event.Scene), "Self", "Any", card)
end

return FuLu
