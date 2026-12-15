Circle.gen = {}

function Circle.gen.cast_circle(player_id, tree, tier)
    local idx = 1
    if tier.level >= 10 then
        idx = 3
    elseif tier.level >= 5 then
        idx = 2
    end
    local frame = Circle.frames[idx]
    if not frame then
        return
    end
    for _, line in ipairs(frame) do
        send_to_char(player_id, tree.ansi .. line .. "&X")
    end
end
