-- 固定卡保护已落位的占格，战斗中免于位移。
return setmetatable({}, { __index = KeywordBase })
