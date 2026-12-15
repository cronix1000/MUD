Circle.state = {}

local function ensure_blob(player_id)
    local blob = magic_get_known(player_id)
    if not blob then
        blob = {}
    end
    if blob.v == nil or blob.v < 2 then
        blob.v = 2
        blob.trees = blob.trees or {}
        blob.known = blob.known or {}
        blob.slots = blob.slots or {}
        blob.practice = blob.practice or {}
    end
    blob.practice = blob.practice or {}
    return blob
end

local function save_blob(player_id, blob)
    magic_set_state(player_id, blob)
    mark_dirty(player_id)
end

local function tree_prefix_of(key)
    return string.sub(key, (string.find(key, ":", 1, true) or 0) + 1)
end

local function is_symbol_word(word)
    if not word or word == "" then
        return false
    end
    local upper = string.upper(word)
    for i = 1, #upper do
        if not Circle.ops[upper:sub(i, i)] then
            return false
        end
    end
    return true
end

function Circle.state.tier_for(tree, mastery_of)
    local unlocked = {}
    local max_len = 0
    local casts_to_learn = 3
    local best_row = tree.tiers[1]
    for _, row in ipairs(tree.tiers) do
        local skill = row.skill or tree.skill
        local level = mastery_of(skill) or 0
        if level >= row.level then
            best_row = row
            for _, sym in ipairs(row.symbols) do
                unlocked[sym] = true
            end
            max_len = math.max(max_len, row.max_len or 2)
            casts_to_learn = row.casts_to_learn or casts_to_learn
        end
    end
    return best_row, unlocked, max_len, casts_to_learn
end

function Circle.state.check_discipline(player_id, tree, which)
    local disc = tree.disciplines and tree.disciplines[which]
    if not disc then
        return true
    end
    if (get_mastery(player_id, disc.skill) or 0) >= (disc.min_level or 1) then
        return true
    end
    local bf = tree.backfire.undisciplined
    if bf then
        send_to_char(player_id, string.format(bf.msg, disc.skill))
        send_room(player_id, bf.room_msg)
        send_prompt(player_id)
    end
    return false
end

function Circle.state.discipline_xp(player_id, tree, which)
    local disc = tree.disciplines and tree.disciplines[which]
    if disc and disc.xp then
        grant_skill_xp(player_id, disc.skill, disc.xp)
    end
end

local function send_room(player_id, template)
    if template and template ~= "" then
        send_to_room_except(player_id, template)
    end
end

function Circle.state.parse_invocation(player_id, params)
    local n = #params
    if n == 0 then
        return { error = "Cast what? Trace the symbols you mean to burn." }
    end

    if is_symbol_word(params[1]) then
        return { incantation = string.upper(params[1]), rest_index = 2 }
    end

    local blob = ensure_blob(player_id)
    local known_names = {}
    for key, entry in pairs(blob.known) do
        if type(entry) == "table" and entry.name then
            known_names[string.lower(entry.name)] = key
        end
    end
    for len = n, 1, -1 do
        local words = {}
        for i = 1, len do
            words[i] = params[i]
        end
        local phrase = string.lower(table.concat(words, " "))
        local key = known_names[phrase]
        if key then
            return { incantation = tree_prefix_of(key), rest_index = len + 1 }
        end
    end

    return { error = "You know no working named '" .. params[1] .. "'. Workings are traced in symbols, or spoken by a name your grimoire holds." }
end

function Circle.state.fail(player_id, tree, res)
    if res.failure == "empty" then
        return { success = false, message = "Cast what? Trace the symbols you mean to burn." }
    end

    local bf = tree.backfire[res.failure]
    if not bf then
        return { success = false, message = "The working fails." }
    end

    if res.failure == "no_target" then
        send_to_char(player_id, bf.msg)
        return { success = false, message = "" }
    end

    local stats = get_stats(player_id)
    if stats then
        if bf.mana and bf.mana > 0 then
            local mana = stats.Mana or 0
            if mana >= bf.mana then
                stats.Mana = mana - bf.mana
            end
        end
        if bf.hp and bf.hp > 0 then
            stats.hp = math.max(1, (stats.hp or 1) - bf.hp)
        end
    end

    local msg = bf.msg
    if res.symbol and msg:find("%%s", 1, false) then
        msg = string.format(msg, res.symbol)
    end
    send_to_char(player_id, msg)
    if res.hint then
        send_to_char(player_id, "  (" .. res.hint .. ")")
    end
    send_room(player_id, bf.room_msg)
    mark_dirty(player_id)
    send_prompt(player_id)
    return { success = false, message = "" }
end

local function register_practice(player_id, tree, casts_to_learn, seq, spell)
    local blob = ensure_blob(player_id)
    local key = "calcination:" .. seq
    if blob.known[key] then
        blob.known[key].uses = (blob.known[key].uses or 0) + 1
    else
        local practice = math.floor((blob.practice[key] or 0) + 1)
        local needed = casts_to_learn or 3
        if practice >= needed then
            blob.known[key] = { name = spell.name, uses = 1 }
            blob.practice[key] = nil
            send_to_char(player_id, "The working settles at last - " .. spell.name .. " is inscribed in your grimoire.")
        else
            blob.practice[key] = practice
            send_to_char(player_id, "The working flickers, half-known. (" .. practice .. "/" .. needed .. ")")
        end
    end
    save_blob(player_id, blob)
end

function Circle.state.inscribe(player_id, tree, tier, res, room_id, casts_to_learn)
    local spell = res.spell
    local cost = math.floor((spell.mana or 0) * (tree.sigil.inscribe_cost_multiplier or 1.5))

    local stats = get_stats(player_id)
    if not stats then
        return { success = false, message = "You are not whole enough to cast." }
    end
    local mana = stats.Mana or 0
    if mana < cost then
        send_to_char(player_id, "Inscribing demands " .. cost .. " mana; your reserves hold " .. mana .. ".")
        return { success = false, message = "" }
    end
    stats.Mana = mana - cost

    local count = Circle.wilds.inscribe(room_id, res.seq, player_id, spell)
    send_to_char(player_id, spell.cast_msg)
    send_to_char(player_id, "The working sinks into the floor as a sigil &R[" .. res.seq .. "]&X - " .. count .. " etched here, " .. tree.sigil.charges .. " charges each.")
    send_room(player_id, spell.room_msg)
    Circle.gen.cast_circle(player_id, tree, tier)
    send_prompt(player_id)

    register_practice(player_id, tree, casts_to_learn, res.seq, spell)
    grant_skill_xp(player_id, tree.skill, spell.xp or 4)
    Circle.state.discipline_xp(player_id, tree, "inscribe")

    return { success = true, message = "" }
end

function Circle.state.attempt(player_id, incantation, target_id)
    local tree_name = "calcination"
    local tree = Circle.trees[tree_name]
    if not tree then
        return { success = false, message = "No such tree of magic." }
    end

    local mastery_of = function(skill_key)
        return get_mastery(player_id, skill_key)
    end
    local tier, unlocked, max_len, casts_to_learn = Circle.state.tier_for(tree, mastery_of)

    local res = Circle.interp.resolve(tree_name, tree, incantation, unlocked, max_len)
    if not res.ok then
        return Circle.state.fail(player_id, tree, res)
    end

    local spell = res.spell
    local seq = res.seq
    local room_id = get_room_id(player_id)

    if Circle.wilds.contains(seq, "@") then
        if not Circle.state.check_discipline(player_id, tree, "inscribe") then
            return { success = false, message = "" }
        end
        return Circle.state.inscribe(player_id, tree, tier, res, room_id, casts_to_learn)
    end

    if spell.target_mode == "enemy" then
        if not Circle.state.check_discipline(player_id, tree, "cast") then
            return { success = false, message = "" }
        end
        if not target_id or target_id <= 0 then
            return Circle.state.fail(player_id, tree, { ok = false, failure = "no_target" })
        end
    end

    local stats = get_stats(player_id)
    if not stats then
        return { success = false, message = "You are not whole enough to cast." }
    end
    local mana = stats.Mana or 0
    if mana < spell.mana then
        send_to_char(player_id, "Your reserves are too thin; the working demands " .. string.format("%d", spell.mana) .. " mana.")
        return { success = false, message = "" }
    end
    stats.Mana = mana - spell.mana
    send_prompt(player_id)

    local magnitude = spell.magnitude
    local wv = Circle.wilds.weave_check(room_id, player_id, seq, res.aspect, target_id)
    if wv.kind == "harmonic" then
        magnitude = magnitude * wv.multiplier
        send_to_char(player_id, "&MYour working locks onto an echo of itself and surges.&X")
        if wv.partner then
            send_to_char(wv.partner, "&MYour recent working answers another caster's - a harmonic surge builds.&X")
        end
    elseif wv.kind == "repeat" then
        magnitude = magnitude * wv.multiplier
        send_to_char(player_id, "&YYou ride your own lingering resonance.&X")
    elseif wv.kind == "aspect" then
        magnitude = magnitude * wv.multiplier
        send_to_char(player_id, "&YThe lingering " .. string.lower(res.aspect) .. " feeds your working.&X")
    elseif wv.kind == "clash" then
        magnitude = magnitude * wv.multiplier
        send_to_char(player_id, "&ROpposing resonances shear through your working.&X")
    end

    local asc = Circle.wilds.ascendant_symbol()
    if Circle.wilds.contains(seq, asc) then
        magnitude = magnitude * (tree.ascendant.multiplier or 1.25)
        send_to_char(player_id, "&MThe hour of " .. string.lower(Circle.ops[asc].op or asc) .. " feeds your working.&X")
    end

    if res.repeats > 0 then
        send_to_char(player_id, "&YThe repeated glyph resonates, and the working swells.&X")
    end

    if spell.target_mode == "enemy" then
        deal_spell_damage(player_id, target_id, magnitude, spell.damageType, spell.verb or spell.name)
        send_to_char(target_id, spell.hit_msg)
    end
    send_to_char(player_id, spell.cast_msg)
    send_room(player_id, spell.room_msg)
    Circle.gen.cast_circle(player_id, tree, tier)

    Circle.wilds.record_cast(room_id, player_id, seq, res.aspect, target_id)
    register_practice(player_id, tree, casts_to_learn, seq, spell)
    grant_skill_xp(player_id, tree.skill, spell.xp or 4)
    Circle.state.discipline_xp(player_id, tree, "cast")

    return { success = true, message = "" }
end

function Circle.state.show_grimoire(player_id)
    local tree_name = "calcination"
    local tree = Circle.trees[tree_name]
    if not tree then
        send_to_char(player_id, "No trees of magic are known to you.")
        return false
    end

    local mastery_of = function(skill_key)
        return get_mastery(player_id, skill_key)
    end
    local tier, unlocked = Circle.state.tier_for(tree, mastery_of)
    local blob = ensure_blob(player_id)

    local mastery = math.floor(mastery_of(tree.skill) or 0)
    send_to_char(player_id, "&M" .. tree.display_name .. "&X - " .. tree.skill .. " level &W" .. mastery .. "&X")
    if tree.disciplines then
        for _, name in ipairs({ "cast", "inscribe" }) do
            local disc = tree.disciplines[name]
            if disc then
                send_to_char(player_id, "  Discipline &W" .. disc.skill .. "&X: level " .. math.floor(mastery_of(disc.skill) or 0))
            end
        end
    end

    local syms = {}
    for sym in pairs(unlocked) do
        syms[#syms + 1] = sym
    end
    table.sort(syms)
    send_to_char(player_id, "  Symbols: &Y" .. table.concat(syms, " ") .. "&X")
    send_to_char(player_id, "  The hour of &M" .. string.lower(Circle.wilds.ascendant_symbol()) .. "&X is ascendant.")

    for _, row in ipairs(tree.tiers) do
        local row_skill = row.skill or tree.skill
        local row_level = mastery_of(row_skill) or 0
        if row_level < row.level then
            send_to_char(player_id, "  At " .. row_skill .. " level &W" .. row.level .. "&X you may add: &Y" .. table.concat(row.symbols, " ") .. "&X")
        end
    end

    local prefix = tree_name .. ":"
    local known_count = 0
    local known_keys = {}
    for key in pairs(blob.known) do
        if string.sub(key, 1, #prefix) == prefix then
            known_keys[#known_keys + 1] = key
        end
    end
    table.sort(known_keys)
    for _, key in ipairs(known_keys) do
        local entry = blob.known[key]
        if type(entry) == "table" then
            known_count = known_count + 1
            local seq = string.sub(key, #prefix + 1)
            send_to_char(player_id, "  &W" .. (entry.name or seq) .. "&X &w[" .. seq .. "]&X - cast " .. string.format("%d", entry.uses or 0) .. " times")
        end
    end

    local practice_keys = {}
    for key in pairs(blob.practice) do
        if string.sub(key, 1, #prefix) == prefix then
            practice_keys[#practice_keys + 1] = key
        end
    end
    table.sort(practice_keys)
    for _, key in ipairs(practice_keys) do
        local seq = string.sub(key, #prefix + 1)
        send_to_char(player_id, "  &w" .. seq .. "&X flickers, half-known (" .. string.format("%d", blob.practice[key]) .. "/" .. string.format("%d", tier.casts_to_learn or 3) .. ")")
    end

    if known_count == 0 and #practice_keys == 0 then
        send_to_char(player_id, "  Your grimoire is empty. Workings lock in as you practice them.")
    end
    return true
end
