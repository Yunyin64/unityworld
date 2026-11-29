local keyword = setmetatable({}, { __index = KeywordBase })

function keyword.OnPreContest(card, ctx)
    -- 用本次出手类型和来源实例判断，场上其他射击卡不干预。
    if ctx:GetObject("ContestCardA") == card and ctx:GetObject("ContestTypeA") == "SheJi" then
        if not ctx:GetObject("ContestBIsDefense") then ctx:CancelContest() end
    elseif ctx:GetObject("ContestCardB") == card and ctx:GetObject("ContestTypeB") == "SheJi" then
        if not ctx:GetObject("ContestAIsDefense") then ctx:CancelContest() end
    end
end

LuaMgr:RegisterKeyword("SheJi", keyword)
