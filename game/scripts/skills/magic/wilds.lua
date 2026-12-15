Circle.wilds = {}

local OPERATIONS = { "C", "U", "D", "S", "X", "M", "T" }

Circle.wilds.rooms = {}

local function room_state(room_id)
    Circle.wilds.rooms[room_id] = Circle.wilds.rooms[room_id] or { casts = {}, sigils = {} }
    return Circle.wilds.rooms[room_id]
end

function Circle.wilds.ascendant_symbol()
    local hour = math.floor((server_time() or 0) / (Circle.trees.calcination.ascendant.rotation_seconds or 3600))
    return OPERATIONS[(hour % #OPERATIONS) + 1]
end

function Circle.wilds.contains(seq, sym)
    return string.find(seq, sym, 1, true) ~= nil
end

function Circle.wilds.weave_check(room_id, player_id, seq, aspect, target_id)
    local cfg = Circle.trees.calcination.weave
    local now = server_time()
    local rs = room_state(room_id)
    local result = { kind = "none", multiplier = 1.0 }

    for _, c in ipairs(rs.casts) do
        if target_id and now - c.time <= cfg.harmonic_window
            and c.player ~= player_id and c.seq == seq and c.target == target_id then
            result.kind = "harmonic"
            result.multiplier = cfg.harmonic_multiplier
            result.partner = c.player
            return result
        end
    end

    if rs.last and now - rs.last.time <= cfg.window then
        if rs.last.player == player_id and rs.last.seq == seq then
            result.kind = "repeat"
            result.multiplier = cfg.repeat_multiplier
        elseif rs.last.aspect == aspect then
            result.kind = "aspect"
            result.multiplier = cfg.aspect_multiplier
        else
            result.kind = "clash"
            result.multiplier = 0.6
        end
    end
    return result
end

function Circle.wilds.record_cast(room_id, player_id, seq, aspect, target_id)
    local now = server_time()
    local rs = room_state(room_id)
    rs.last = { player = player_id, seq = seq, aspect = aspect, time = now }
    rs.casts[#rs.casts + 1] = { player = player_id, seq = seq, aspect = aspect, target = target_id, time = now }
    for i = #rs.casts, 1, -1 do
        if now - rs.casts[i].time > 60 then
            table.remove(rs.casts, i)
        end
    end
end

function Circle.wilds.inscribe(room_id, seq, owner_id, spell)
    local rs = room_state(room_id)
    local charges = Circle.trees.calcination.sigil.charges
    rs.sigils[#rs.sigils + 1] = {
        seq = seq,
        owner = owner_id,
        charges = charges,
        name = spell.name,
        target_mode = spell.target_mode,
        damageType = spell.damageType,
        verb = spell.verb,
        magnitude = spell.magnitude,
    }
    return #rs.sigils
end

function Circle.wilds.on_room_enter(room_id, entity_id)
    local rs = Circle.wilds.rooms[room_id]
    if not rs or #rs.sigils == 0 then
        return
    end

    local marks = {}
    for _, s in ipairs(rs.sigils) do
        marks[#marks + 1] = "[" .. s.seq .. "]"
    end
    send_to_char(entity_id, "Sigils smolder on the floor: &R" .. table.concat(marks, " ") .. "&X")

    local entry = rs.sigils[math.random(#rs.sigils)]
    if entry.owner == entity_id then
        send_to_char(entity_id, "You slip past your own sigil untouched.")
        return
    end

    if entry.target_mode == "enemy" then
        deal_spell_damage(entry.owner, entity_id, entry.magnitude, entry.damageType, entry.verb or "sear")
        send_to_char(entity_id, "A sigil flares beneath your feet - " .. (entry.name or "a working") .. " erupts!")
    else
        send_to_char(entity_id, "A sigil pulses beneath your feet and gutters out.")
    end

    for _, s in ipairs(rs.sigils) do
        s.charges = s.charges - 1
    end
    if #rs.sigils > 1 then
        send_to_char(entity_id, "The crowded sigils destabilize each other.")
    end
    for i = #rs.sigils, 1, -1 do
        if rs.sigils[i].charges <= 0 then
            table.remove(rs.sigils, i)
        end
    end
end

subscribe("RoomEntered", function(data)
    Circle.wilds.on_room_enter(data.room_id, data.entity_id)
end)
