import { getPool } from '../../utils/db'

export default defineEventHandler(async () => {
  const pool = getPool()
  const count = (sql: string, ...params: unknown[]) =>
    pool.query<{ c: string }>(sql, params).then((res) => Number(res.rows[0]?.c ?? 0))
  const countEntities = (type: string) =>
    count(`select count(*) as c from world.entities where entity_type = $1`, type)

  const [
    regions, rooms, mobs, npcMobs, items, interactables,
    lootTables, skills, quests, recipes, dialogues, players, roomContent,
  ] = await Promise.all([
    countEntities('region'),
    countEntities('room'),
    countEntities('mob'),
    count(`select count(*) as c from world.entities where entity_type = 'mob' and doc->>'ai' = 'passive_npc'`),
    countEntities('item'),
    countEntities('interactable'),
    countEntities('loot_table'),
    countEntities('skill'),
    countEntities('quest'),
    countEntities('recipe'),
    countEntities('dialogue'),
    count(`select count(*) as c from players.player_players`),
    pool.query<{ exits: string; spawns: string }>(
      `select
         coalesce(sum((select count(*) from jsonb_object_keys(case when jsonb_typeof(doc->'exits') = 'object' then doc->'exits' else '{}'::jsonb end))), 0) as exits,
         coalesce(sum(case when jsonb_typeof(doc->'spawns') = 'array' then jsonb_array_length(doc->'spawns') else 0 end), 0) as spawns
       from world.entities where entity_type = 'room'`,
    ),
  ])

  return {
    regions,
    rooms,
    exits: Number(roomContent.rows[0]?.exits ?? 0),
    spawns: Number(roomContent.rows[0]?.spawns ?? 0),
    mobs,
    npc_mobs: npcMobs,
    items,
    interactables,
    loot_tables: lootTables,
    skills,
    quests,
    recipes,
    dialogues,
    players,
  }
})
