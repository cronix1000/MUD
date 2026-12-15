```mermaid
flowchart TD
    %% Skill system map — rework view
    %% Green = keep as-is | Orange = rework (wire it, reshape it, or replace it)

    subgraph CONTENT["Content — admin + Postgres  (world layer)"]
        skillDocs["Skill docs<br/>world.entities — data-driven,<br/>activation field loaded but unused"]
        itemDocs["Item docs<br/>default_skill / passive_skills"]
        playerDocs["Player state doc<br/>state.skills, monster_kills, variables"]
    end

    subgraph LOAD["Load & factories  (engine)"]
        skillFactory["SkillFactory<br/>skillLookup / skillKeyByEntity"]
        itemFactory["ItemFactory<br/>→ primarySkillId / extraSkillIds"]
        playerFactory["PlayerFactory<br/>hydrate progress + kill tracker"]
        mobFactory["MobFactory<br/>LevelComponent on every mob"]
    end

    subgraph COMP["Runtime components  (engine)"]
        skillDef["SkillDefinitionComponent<br/>name/desc/type only — add verb,<br/>activation, check params"]
        skillHolder["SkillHolderComponent<br/>aliases + level/xp/uses + cooldowns"]
        itemComp["ItemComponent.primarySkillId<br/>equipped weapon mastery link"]
        mobLevel["Mob LevelComponent<br/>+ MonsterKillTracker"]
    end

    subgraph CMD["Entrypoints & commands  (engine)"]
        cmdInit["CommandInitializer<br/>never registers AbilityCommandHandler"]
        abilityHandler["AbilityCommandHandler<br/>DEAD FRONT DOOR: HandleAbilityCall<br/>never registered; HandleCastCall is a stub"]
        commandRegistry["CommandRegistry / CommandTrie<br/>static commands only — needs<br/>dynamic skill command registration"]
        equipAliases["Equip → skillAliases<br/>InventorySystem.cpp:66-78"]
        magicBlob["Magic known-codes blob<br/>stringVars JSON — bind codes<br/>to skill entities"]
    end

    subgraph SYS["Systems & Lua logic"]
        targeting["TargetingSystem<br/>resolve target → SkillIntent / attack intent"]
        skillSystem["SkillSystem<br/>cooldown / windup → Lua on_use<br/>with mastery + power context"]
        luaSkills["scripts/skills/*.lua<br/>blades, alchemy, magic —<br/>world logic stays here"]
        combatSystem["CombatSystem<br/>flat 5% crit → replace with d100<br/>opposed roll vs mob Level"]
    end

    subgraph XPG["XP & progression  (engine)"]
        skillXP["Skill XP grants<br/>flat 10/use + 50/kill<br/>→ degree/difficulty-based"]
        killXP["Kill XP hook<br/>repeat decay + xp_reward override"]
        playerXP["PlayerXP stored level<br/>later: derived rating from skills<br/>data round-trip stays"]
        powerCalc["PowerCalculator<br/>single-skill mastery bonus<br/>→ data-weighted multi-skill rating"]
    end

    skillDocs --> skillFactory
    itemDocs --> itemFactory
    playerDocs --> playerFactory
    skillFactory --> skillDef
    itemFactory --> itemComp
    playerFactory --> skillHolder
    mobFactory --> mobLevel

    skillHolder -->|typed word lookup| abilityHandler
    itemComp --> equipAliases
    cmdInit --> commandRegistry
    commandRegistry --> abilityHandler
    equipAliases --> commandRegistry
    abilityHandler --> targeting
    magicBlob --> skillSystem

    targeting --> skillSystem
    skillSystem --> combatSystem
    skillSystem --> luaSkills
    skillSystem --> skillXP
    combatSystem -->|HandleDeath| killXP
    killXP --> playerXP
    skillXP --> powerCalc

    skillXP -->|AddXP| skillHolder
    killXP -->|reads mob level| mobLevel
    itemComp --> powerCalc
    skillHolder --> powerCalc
    playerXP -->|round-trip on save| playerDocs

    classDef keep fill:#22c55e1f,stroke:#22c55e,stroke-width:1px
    classDef rework fill:rgba(249,115,22,0.15),stroke:#f97316,stroke-width:1.5px
    class skillDocs,itemDocs,playerDocs,skillFactory,itemFactory,playerFactory,mobFactory,skillHolder,itemComp,mobLevel,equipAliases,targeting,skillSystem,luaSkills,killXP keep
    class skillDef,cmdInit,abilityHandler,commandRegistry,magicBlob,combatSystem,skillXP,playerXP,powerCalc rework
```