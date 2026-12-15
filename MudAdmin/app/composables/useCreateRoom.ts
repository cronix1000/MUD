import type { ConfirmOptions } from '~/components/ui/UiConfirmDialog.vue'

export interface CreateRoomRequest {
  regionId: string
  fromRoomId: number | null
  direction: string | null
  floor?: string
}

interface RoomRecord {
  record: { doc: Record<string, unknown>; parent_id: string | null }
}

type ExitDoc = Record<string, unknown>

const OPPOSITE_DIR: Record<string, string> = {
  north: 'south',
  south: 'north',
  east: 'west',
  west: 'east',
}

const NEW_ROOM_WIDTH = 10
const NEW_ROOM_HEIGHT = 8

function exitsOf(doc: Record<string, unknown>): Record<string, ExitDoc> {
  const exits = doc.exits
  return exits && typeof exits === 'object' && !Array.isArray(exits) ? (exits as Record<string, ExitDoc>) : {}
}

function roomLabel(id: number, doc: Record<string, unknown>) {
  const name = String(doc.name ?? '').trim()
  return `#${id}${name ? ` ${name}` : ''}`
}

export function useCreateRoom(confirm: (opts: ConfirmOptions) => Promise<boolean>) {
  const toast = useToast()
  const creating = ref(false)

  async function createRoom(req: CreateRoomRequest): Promise<number | null> {
    if (creating.value) return null
    creating.value = true

    const { regionId, fromRoomId, direction } = req
    const roomUrl = (id: number) => `/api/entities/room/${encodeURIComponent(`${regionId}::${id}`)}`

    try {
      let source: RoomRecord | null = null
      let replaces: string | null = null
      if (fromRoomId !== null) {
        source = await $fetch<RoomRecord>(roomUrl(fromRoomId)).catch(() => null)
        if (!source) {
          toast.error(`Room #${fromRoomId} could not be loaded, so nothing was created.`)
          return null
        }
        const existing = direction ? exitsOf(source.record.doc)[direction] : undefined
        if (existing) {
          replaces = `Room #${fromRoomId} already has a ${direction} exit, to room #${Number(existing.target_room ?? 0)}. The new room replaces it.`
        }
      }

      const suggested = await $fetch<{ suggested_room_id: number }>('/api/rooms/next-free-id', {
        query: { region_id: regionId },
      })
      const newId = Number(suggested.suggested_room_id)
      if (!Number.isSafeInteger(newId) || newId <= 0) {
        throw new Error('The next free room number could not be determined.')
      }
      if (await $fetch(roomUrl(newId)).then(() => true).catch(() => false)) {
        throw new Error(`Room #${newId} already exists, so nothing was created.`)
      }

      const where = source && direction
        ? `${direction} of ${roomLabel(fromRoomId!, source.record.doc)}, joined by exits in both directions`
        : `in ${regionId}`
      const ok = await confirm({
        title: 'Create room',
        body: [`Add room #${newId} ${where}?`, replaces, 'It is written to the world straight away.']
          .filter(Boolean)
          .join('\n\n'),
        confirmLabel: 'Create',
        danger: !!replaces,
      })
      if (!ok) return null

      const sourceDoc = source?.record.doc ?? {}
      const back = direction ? OPPOSITE_DIR[direction] : undefined
      const exits: Record<string, ExitDoc> = {}
      if (back) {
        exits[back] = {
          target_room: fromRoomId,
          dest_x: Number(sourceDoc.spawn_x ?? -1),
          dest_y: Number(sourceDoc.spawn_y ?? -1),
          is_one_way: false,
          is_portal: false,
          auto_trigger: true,
        }
      }
      const floor = req.floor ?? '.'
      const doc: Record<string, unknown> = {
        region_id: regionId,
        room_id: newId,
        name: 'New Room',
        description: '',
        width: NEW_ROOM_WIDTH,
        height: NEW_ROOM_HEIGHT,
        layout: Array.from({ length: NEW_ROOM_HEIGHT }, () => floor.repeat(NEW_ROOM_WIDTH)),
        spawn_x: Math.floor(NEW_ROOM_WIDTH / 2),
        spawn_y: Math.floor(NEW_ROOM_HEIGHT / 2),
        zone_id: Number(sourceDoc.zone_id ?? 0),
        scripts: {},
        exits,
        spawns: [],
      }
      if (sourceDoc.terrain != null && sourceDoc.terrain !== '') doc.terrain = sourceDoc.terrain
      await $fetch('/api/entities/room', { method: 'POST', body: { id: `${regionId}::${newId}`, doc } })

      let linked = true
      if (source && direction) {
        const latest = await $fetch<RoomRecord>(roomUrl(fromRoomId!)).catch(() => source)
        const latestExits = exitsOf(latest.record.doc)
        if (latestExits[direction] && !replaces) {
          linked = false
          toast.error(`Room #${newId} was created, but room #${fromRoomId} gained a ${direction} exit meanwhile, so the two are not joined.`)
        } else {
          latestExits[direction] = {
            target_room: newId,
            dest_x: -1,
            dest_y: -1,
            is_one_way: false,
            is_portal: false,
            auto_trigger: true,
          }
          linked = await $fetch(roomUrl(fromRoomId!), {
            method: 'PUT',
            body: { doc: latest.record.doc, parent_id: latest.record.parent_id },
          }).then(() => true).catch(() => false)
          if (!linked) {
            toast.error(`Room #${newId} was created, but the ${direction} exit from room #${fromRoomId} could not be saved. Add it by hand.`)
          }
        }
      }

      toast.success(`Room #${newId} created ${where}${linked ? '' : ' (not linked)'}`)
      return newId
    } catch (e: unknown) {
      const err = e as { data?: { statusMessage?: string }; message?: string }
      toast.error(err.data?.statusMessage ?? err.message ?? 'The room could not be created')
      return null
    } finally {
      creating.value = false
    }
  }

  return { creating, createRoom }
}
