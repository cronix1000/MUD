# Casting

Discovery-based magic. Players trace sequences of operation-symbols ("workings") that compose into spells. There is no spell list to learn from a teacher — the grammar is the magic, and every valid permutation does something. Players discover what sequences do by experimenting, practicing, and trading knowledge.

All magic content lives in `ModularMudServer/scripts/skills/magic/` (Lua). The C++ side is a thin front door plus combat math. Content edits need a server restart; no migrations.

## The alphabet

Symbols are the seven alchemical operations, matching `CombatSystem::IsMagicDamage` exactly. Registered in `runes.lua` (`Circle.ops`).

| Symbol | Operation    | Damage aspect  | Tier |
|--------|--------------|----------------|------|
| `C`    | Calcination  | Heat           | 1    |
| `U`    | Creation     | Creation       | 1    |
| `D`    | Dissolution  | Dissolution    | 2    |
| `S`    | Seperation   | Seperation     | 2    |
| `X`    | Conjunction  | Conjunction    | 3    |
| `M`    | Death        | Death          | 3    |
| `T`    | Distillation | Distillation   | 3    |
| `@`    | Anchor       | —              | 4 (circles, not yet implemented) |

## Grammar

Read in order, left to right. Each operation transforms the accumulated working; order matters and every permutation is a distinct spell. No base/anchor symbol is required at tier 1.

- `C` — heat at your palms (self cantrip)
- `CU` — heat shaped into creation: an invisible force hand that slams the target
- `UC` — created matter infused with heat: burning cinders
- `CD`, `DC`, `UD`, ... — whatever the tree registry names them, or generic "Unshaped Working" if unnamed

The interpreter (`interpreter.lua`) is a pure resolver: symbols in, spell definition or failure class out, no player state. Inscribed ground circles (roadmap) will reuse it.

## Trees, tiers, and disciplines

A **tree** is a registered school (`Circle.trees`, e.g. `calcination`) that owns gating skills, a tier ladder, spell registry, backfire table, and art color. Gating is two-axis:

- **Vocabulary** — the tree's base skill (`calcification`) gates which symbols exist for you, via tier rows. Rows may override `skill` per row (the `@` Anchor row is gated by `runic`, not calcification).
- **Disciplines** — the actions are gated by discipline skills (`tree.disciplines`): `casting` to fire workings at targets, `runic` to inscribe sigils. Each discipline levels from its own action (combat casts grant casting xp, inscriptions grant runic xp) plus the tree skill.

`get_mastery` returns **0 for a missing skill doc**, so a discipline/skill gate is only passable once its doc exists in `world.entities` (`command` must be `""`). Required docs: `calcification`, `casting`, `runic`.

Current ladder:

| Gate                          | Unlocks        | Max length | Casts to learn |
|-------------------------------|----------------|------------|----------------|
| calcification 1               | C, U           | 2          | 3              |
| calcification 2               | + D            | 3          | 4              |
| runic 1                       | + @ (inscribe) | 4          | 4              |
| calcification 4               | + S            | 3          | 4              |

`max_len` and per-tier vocabulary are the anti-brute-force walls: players cannot type sequences containing symbols their tier does not include.

## Cast pipeline

```
cast CU dummy
  CommandRegistry "cast" -> AbilityCommandHandler::HandleCastCall
    -> ScriptManager::ParseInvocation  (Lua: Circle.state.parse_invocation)
         symbol-like first word  -> incantation = that word, rest = target words
         otherwise               -> longest-prefix match against the player's grimoire spell names
         no match                -> "You know no working named '...' "
    -> TargetingIntentComponent (verb="cast", incantation, target query)
  TargetingSystem resolves the target (multi-target prompts reused)
    -> ScriptManager::ExecuteCast -> Circle.state.attempt
         tier gate (get_mastery) -> mana check/spend (get_stats.Mana)
         -> Circle.interp.resolve
         success: deal_spell_damage (CombatSystem magic math: MagicPower vs MagicDefense, crit, variance)
                  or self-cantrip messages; circle art; practice/lock-in; grant_skill_xp
         failure: backfire table (mana burn, HP bite, graded hints)
```

## Discovery: practice-to-learn

Incantations spread socially; spells do not. A valid sequence the player has not locked in casts at full effect but only **counts practice**: after `casts_to_learn` successful casts it is inscribed in the grimoire (`known`), after which it can be cast **by name** (`cast Force Hand`), including mid-sentence with a target (`cast Force Hand dummy`).

## Backfire and hints

Failure classes, from `trees.<tree>.backfire` in `runes.lua`:

| Class     | Trigger                            | Cost                  |
|-----------|------------------------------------|-----------------------|
| unknown   | glyph outside the alphabet         | 1 mana, graded hint   |
| locked    | glyph exists but not yet unlocked  | 1 mana                |
| too_long  | more symbols than tier max_len     | 3 mana + 2 HP         |
| latent    | registered spell marked latent     | 1 mana                |
| no_target | enemy spell cast without a target  | none                  |

Every failure names its axis (shape vs vocabulary vs length) so experiments always teach something. Hint warmth varies: one invalid glyph among valid ones reads "the shape almost held".

## Mana

`StatComponent::Mana` is spent by casts and backfires. Equipment with `magic_defense`/mana bonuses affects it (InventorySystem). There is **no mana regeneration yet** — deliberate tech debt; shrines with `blessing_type = "mana"` are the only restore path today.

## Emergent mechanics (`wilds.lua`)

All config lives in the tree registry (`weave`, `repetition`, `ascendant`, `sigil`).

**Repetition** — repeated glyphs resonate: each extra occurrence multiplies magnitude (x1.4) and mana (+100% per extra), announced as "the repeated glyph resonates".

**Weaving (room resonance)** — every cast leaves resonance in its room for `weave.window` seconds. The next cast there interacts with it:
- same sequence, same caster → *repeat weave* (x1.6): "You ride your own lingering resonance"
- different sequence, same leading aspect → *aspect weave* (x1.25)
- different aspect → *clash* (x0.6): "Opposing resonances shear through your working"
- two casters, same sequence, same target within `harmonic_window` → *harmonic surge* (x1.8), announced to both

**Ascendant symbol** — one operation is ascendant, rotating every `rotation_seconds` of server uptime (deterministic; `skills casting` shows it). Workings containing it gain x1.25: "The hour of calcination feeds your working."

**Sigils (Anchor)** — once `@` unlocks (tier 3), a cast containing `@` is **inscribed** instead of fired (costs `inscribe_cost_multiplier` x mana). The sigil lingers in the room with `charges`; `RoomEntered` fires its stored spell at whoever enters (owner exempt, self-mode sigils just pulse). Sigils standing near each other destabilize: on trigger one fires at random and **every** sigil loses a charge. In-memory only — sigils fade on server restart (persistence to room entities is roadmap).

## Player state (blob v2)

`players.player_players.state` -> `variables.stringVars["magic"]`, seeded by `CreateMagicBindings`:

```json
{"v":2,"trees":{},"known":{},"slots":{},"practice":{}}
```

- `known` — `"calcination:CU": {"name": "Force Hand", "uses": n}`
- `practice` — `"calcination:UC": 2` (casts toward lock-in)
- `slots` — reserved for quick-cast binds

Written through `magic_get_known` / `magic_set_state` + `mark_dirty`; persists on the 60s dirty save and on logout.

## Content authoring

Everything in `runes.lua`. Restart the server to apply.

- **Add a spell**: entry in `trees.calcination.spells` keyed by sequence (`["CD"]`). Fields: `name` (enables name-casting), `target_mode` (`self`/`enemy`), `damageType` (see alphabet table for magic-mitigated types), `verb` (lowercase combat text), `magnitude`, `mana`, `cast_msg`/`room_msg` (`%s` = caster)/`hit_msg`, `xp`, optional `latent = true`.
- **Unnamed sequences still work**: the `generic_spell` block computes magnitude/mana from length — naming a spell is flavor + tuning, not enablement.
- **Add a symbol**: `Circle.ops` entry + add the letter to a tier's `symbols`. A tier row's optional `skill` gates that row by a different discipline skill.
- **Disciplines**: `tree.disciplines` maps an action (`cast`, `inscribe`) to `{skill, min_level, xp}` — the gate and its XP drip.
- **Pacing**: tier `level` thresholds, `casts_to_learn`, per-spell `xp`.

## C++ surface

| Piece | Where |
|---|---|
| `cast` command + incantation parsing | `AbilityCommandHandler.cpp` (`RegisterAll` wired in `CommandInitializer`) |
| Target routing (incl. self-cast) | `TargetingSystem.cpp` (`TargetingIntentComponent::incantation`) |
| Lua bridge | `ScriptManager::ExecuteCast` / `ParseInvocation` / `ShowGrimoire` |
| Bindings | `send_to_char`, `send_to_room_except`, `get_mastery`, `grant_skill_xp`, `deal_spell_damage`, `magic_get_known`, `magic_set_state`, `mark_dirty` |
| Damage math | `CombatSystem::DealSpellDamage` (public wrapper over `ProcessAttack`) |
| `skills` / `skills casting` | `SkillsCommandHandler.cpp` + `Circle.state.show_grimoire` |

## Roadmap

1. **Trace mode** — low-power experimental cast: cheap, graded hints, no lock-in progress. The safe-experiment dial.
2. **Tier-2 content** — named Dissolution/Seperation spells so unlocks have payoffs.
3. **Tree routing** — `state.lua` hardcodes `calcination`; generalize tree selection (color/word) to let tree #2 go live (color-as-spell-identity axis).
4. **MAGICAL-zone resonance** — hint warmth and lock-in speed scale with `ZoneClimateComponent::MAGICAL` rooms; casting labs become places.
5. **Sigil persistence** — sigils are in-memory today; persist (tree, sequence, charges, owner) onto room entities/interactables (`alchemy_circle_id` meta key reserved) so wards survive restarts, and surface them in `look`.
6. **Grimoire items + slots** — transfer one known spell to another player; bind incantations to short aliases.
