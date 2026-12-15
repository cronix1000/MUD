Circle.interp = {}

local function split_symbols(incantation)
    local symbols = {}
    if not incantation then
        return symbols
    end
    for ch in incantation:gmatch("%S") do
        table.insert(symbols, string.upper(ch))
    end
    return symbols
end

local function apply_repetition(tree, spell, symbols)
    local seen = {}
    local extra = 0
    for _, sym in ipairs(symbols) do
        if seen[sym] then
            extra = extra + 1
        end
        seen[sym] = true
    end
    if extra == 0 then
        return spell, 0
    end

    local cfg = tree.repetition or {}
    local copy = {}
    for k, v in pairs(spell) do
        copy[k] = v
    end
    copy.magnitude = (copy.magnitude or 1.0) * ((cfg.multiplier or 1.4) ^ extra)
    copy.mana = math.floor((copy.mana or 0) * (1 + extra * (cfg.mana_step or 1.0)))
    return copy, extra
end

function Circle.interp.resolve(tree_name, tree, incantation, unlocked, max_len)
    local symbols = split_symbols(incantation)
    if #symbols == 0 then
        return { ok = false, failure = "empty" }
    end

    local invalid_count = 0
    local last_invalid = nil
    for _, sym in ipairs(symbols) do
        if not Circle.ops[sym] then
            invalid_count = invalid_count + 1
            last_invalid = sym
        end
    end
    if invalid_count > 0 then
        local hint_key = (invalid_count == 1 and #symbols > 1) and "unknown_partial" or "unknown"
        return { ok = false, failure = "unknown", symbol = last_invalid, hint = tree.hints[hint_key] }
    end

    for _, sym in ipairs(symbols) do
        if not unlocked[sym] then
            return { ok = false, failure = "locked", symbol = sym, hint = string.format(tree.hints.locked, sym) }
        end
    end

    if #symbols > max_len then
        return { ok = false, failure = "too_long", hint = tree.hints.too_long }
    end

    local seq = table.concat(symbols)
    local aspect = Circle.ops[symbols[1]].aspect
    local spell = tree.spells and tree.spells[seq]
    local named = false

    if spell then
        if spell.latent then
            return { ok = false, failure = "latent" }
        end
        named = true
    else
        local generic = tree.generic_spell
        local is_single = (#symbols == 1)
        spell = {
            name = generic.name,
            target_mode = is_single and "self" or generic.target_mode,
            damageType = aspect,
            verb = "sear",
            magnitude = generic.base_magnitude + generic.magnitude_step * (#symbols - 1),
            mana = generic.mana_per_symbol * #symbols,
            generic = true,
        }
        if is_single then
            spell.cast_msg = "You shape " .. Circle.ops[symbols[1]].op .. " through the working, and it settles around you like a second skin."
            spell.room_msg = "%s weaves " .. Circle.ops[symbols[1]].op .. " into a quiet working that settles around them."
        else
            spell.cast_msg = "You pour the working outward, " .. Circle.ops[symbols[1]].op .. " made raw and unhoned."
            spell.room_msg = "%s hurls an unshaped working across the room."
        end
    end

    local final_spell, repeats = apply_repetition(tree, spell, symbols)
    return {
        ok = true,
        seq = seq,
        spell = final_spell,
        named = named,
        aspect = aspect,
        repeats = repeats,
    }
end
