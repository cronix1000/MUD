local STONE = "■"
local RUNE_SPARK = "✩"
local RUNE_BLOOM = "❁"

local function build_ring(radius, runes)
    local width = radius * 2 + 1
    local center = radius + 1
    local lines = {}
    for dy = -radius, radius do
        local cells = {}
        local edge = radius - math.abs(dy)
        cells[center - edge] = STONE
        cells[center + edge] = STONE
        if dy == 0 and runes and #runes > 0 then
            if #runes == 1 then
                cells[center] = runes[1]
            else
                cells[center - 1] = runes[1]
                cells[center + 1] = runes[2]
            end
        end
        local line = {}
        for c = 1, width do
            line[c] = cells[c] or " "
        end
        local drawn = table.concat(line)
        lines[#lines + 1] = drawn:gsub("%s+$", "")
    end
    return lines
end

Circle.frames = {
    [1] = build_ring(2, { RUNE_SPARK }),
    [2] = build_ring(3, { RUNE_SPARK, RUNE_BLOOM }),
    [3] = build_ring(5, { RUNE_SPARK, RUNE_BLOOM }),
}
