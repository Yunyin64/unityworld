-- 燎原诀
local card = setmetatable({}, { __index = CardBase })

function card:ModifyDamageOut(ctx)
    local hit = ctx:GetObject("DamageInfo")
    if hit.ElementType.Kind ~= BaseElementType.Huo then return end
    local missing = ReadStageResource(ctx, self.m_Owner, "Self", "MP", "Missing")
    hit.Damage = hit.Damage + math.floor(missing / 10)
end

return card
