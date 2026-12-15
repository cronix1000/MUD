export interface ExitLink {
  direction: string
  target: number
  twoWay: boolean
}

export interface ReciprocalChange {
  roomId: number
  direction: string
  kind: 'add' | 'remove'
}

export interface ExitDoc {
  target_room: number
  dest_x: number
  dest_y: number
  is_one_way: boolean
  is_portal: boolean
  auto_trigger: boolean
  portal_name?: string
}

const OPPOSITE: Record<string, string> = {
  north: 'south',
  south: 'north',
  east: 'west',
  west: 'east',
  up: 'down',
  down: 'up',
}

export function oppositeDirection(direction: string): string | undefined {
  return OPPOSITE[direction]
}

function sameLink(a: ExitLink, b: ExitLink) {
  return a.direction === b.direction && a.target === b.target && a.twoWay === b.twoWay
}

export function planReciprocalExits(roomId: number, before: ExitLink[], after: ExitLink[]): ReciprocalChange[] {
  const changes: ReciprocalChange[] = []
  for (const b of before) {
    if (!b.twoWay || b.target === roomId) continue
    if (after.some((a) => sameLink(a, b))) continue
    const back = OPPOSITE[b.direction]
    if (back) changes.push({ roomId: b.target, direction: back, kind: 'remove' })
  }
  for (const a of after) {
    if (!a.twoWay || a.target === roomId) continue
    if (before.some((b) => sameLink(a, b))) continue
    const back = OPPOSITE[a.direction]
    if (back) changes.push({ roomId: a.target, direction: back, kind: 'add' })
  }
  return changes
}

export function applyReciprocalChange(
  exits: Record<string, ExitDoc>,
  roomId: number,
  change: ReciprocalChange,
  arrival: { dest_x: number; dest_y: number; is_portal: boolean },
): 'removed' | 'added' | 'not-ours' | 'occupied' | 'nothing' {
  const existing = exits[change.direction]
  if (change.kind === 'remove') {
    if (!existing) return 'nothing'
    if (Number(existing.target_room) !== roomId) return 'not-ours'
    delete exits[change.direction]
    return 'removed'
  }
  if (existing) return Number(existing.target_room) === roomId ? 'nothing' : 'occupied'
  exits[change.direction] = {
    target_room: roomId,
    dest_x: arrival.dest_x,
    dest_y: arrival.dest_y,
    is_one_way: false,
    is_portal: arrival.is_portal,
    auto_trigger: true,
  }
  return 'added'
}
