-- 常驻卡必须在配装保存与进战时占有合法卡位。
LuaMgr:RegisterKeyword("Resident", setmetatable({}, { __index = KeywordBase }))
