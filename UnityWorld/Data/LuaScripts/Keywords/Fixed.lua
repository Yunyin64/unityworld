-- 固定卡保护已落位的占格，战斗中免于位移。
LuaMgr:RegisterKeyword("Fixed", setmetatable({}, { __index = KeywordBase }))
