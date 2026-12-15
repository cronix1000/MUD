function MeleeSkill(def)
    return {
        name = def.name,
        type = "combat",
        cooldown = def.cooldown or 2.0, -- Default if missing

        -- The Data needed for the logic
        data = {
            multiplier = def.multiplier or 1.0,
            range = def.range or 0,
            milestones = def.milestones or {},
            synergies = def.synergies or {}
        },
        on_execute = function(self, ctx)
            local mult = self.data.multiplier
            local tags = {}

            for _, s in ipairs(self.data.synergies) do
                if get_mastery(ctx.sourceID, s.skill) >= (s.level or 1) then
                    if s.type == "buff_dmg" then mult = mult * (s.amount or 1.0) end
                    if s.type == "add_tag" and s.tag then tags[#tags + 1] = s.tag end
                end
            end

            return {
                success = true,
                actionType = "attack",
                magnitude = mult,
                damageType = def.damageType or "blunt",
                dataString = def.verb or "hit",
                addedTags = tags
            }
        end
    }
end
