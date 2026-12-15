export type EntityType = 'room' | 'npc' | 'mob' | 'item' | 'quest' | 'region' | 'skill' | 'skill_category' | 'recipe' | 'interactable' | 'resource' | 'zone' | 'loot_table' | 'terrain' | 'dialogue' | 'faction' | 'class' | 'race' | 'shop' | 'board'

export interface WikiToken {
  type: 'text' | 'link'
  text: string
  entityType?: EntityType
  entityId?: string
  start: number
  end: number
}

const WIKI_LINK = /\[\[([a-z]+):([^\]]+)\]\]/g

export function parseWiki(text: string): WikiToken[] {
  const tokens: WikiToken[] = []
  let lastEnd = 0
  let match: RegExpExecArray | null
  WIKI_LINK.lastIndex = 0
  while ((match = WIKI_LINK.exec(text)) !== null) {
    if (match.index > lastEnd) {
      tokens.push({ type: 'text', text: text.slice(lastEnd, match.index), start: lastEnd, end: match.index })
    }
    tokens.push({
      type: 'link',
      text: match[0],
      entityType: match[1] as EntityType,
      entityId: match[2],
      start: match.index,
      end: match.index + match[0].length,
    })
    lastEnd = match.index + match[0].length
  }
  if (lastEnd < text.length) {
    tokens.push({ type: 'text', text: text.slice(lastEnd), start: lastEnd, end: text.length })
  }
  return tokens
}

export function entityHref(type: EntityType, id: string): string {
  const routeType = type === 'npc' ? 'mob' : type
  return `/entities/${routeType}/${encodeURIComponent(id)}`
}

export const ENTITY_PAINT: Record<EntityType, string> = {
  room: '#008000',
  npc: '#008080',
  mob: '#800000',
  item: '#808000',
  quest: '#c08000',
  region: '#000080',
  skill: '#800080',
  recipe: '#00a0a0',
  interactable: '#c040a0',
  resource: '#40a000',
  zone: '#0000c0',
  loot_table: '#c06000',
  skill_category: '#6000a0',
  terrain: '#6a9a00',
  dialogue: '#b060d0',
  faction: '#c00060',
  class: '#4060e0',
  race: '#40a0c0',
  shop: '#a08868',
  board: '#707070',
}

export function isWikiEntityType(type: string): type is EntityType {
  return Object.prototype.hasOwnProperty.call(ENTITY_ICONS, type)
}

export const knownTypes: EntityType[] = ['room', 'npc', 'mob', 'item', 'quest', 'region', 'skill', 'skill_category', 'recipe', 'interactable', 'resource', 'zone', 'loot_table', 'terrain', 'dialogue', 'faction', 'class', 'race', 'shop', 'board']

export const ENTITY_ICONS: Record<EntityType, string> = {
  room: '#',
  npc: '@',
  mob: '!',
  item: '·',
  quest: '?',
  region: '~',
  skill: '*',
  recipe: '+',
  interactable: '^',
  resource: 'Ŧ',
  zone: '§',
  loot_table: '%',
  skill_category: '*',
  terrain: '~',
  dialogue: '"',
  faction: 'F',
  class: 'C',
  race: 'R',
  shop: '$',
  board: 'B',
}
