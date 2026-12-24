-- 临时卡在实际离场或战末登记销毁。
local Temp = setmetatable({}, { __index = KeywordBase })

function Temp.OnLeave()
    return "DestroyCard"
end

Temp.OnStageEnd = Temp.OnLeave
Temp.OnCombatEnd = Temp.OnLeave
return Temp
