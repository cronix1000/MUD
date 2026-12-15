-- Harvest skills: verbs that break resource nodes (trees, ore, mounds).
-- Damage comes from the wielder's Power (weapon + stats) via ProcessAttack;
-- the resource death branch in CombatSystem claims the node when it hits 0.

skills["woodcutting"] = {
    name = "Wood Cutting",
    type = "resource",
    on_execute = function(self, ctx)
        return {
            success = true,
            actionType = "attack",
            magnitude = 1.0,
            damageType = "chop",
            dataString = "chop at"
        }
    end
}
