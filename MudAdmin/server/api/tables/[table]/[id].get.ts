import { assertTable, getColumns, getRow } from '../../../utils/db'
import { decodeCompositeKey, isCompositeKey } from '../../../utils/composite-key'

export default defineEventHandler(async (event) => {
  const table = getRouterParam(event, 'table')!
  const rawId = getRouterParam(event, 'id')!
  assertTable(table)
  const id = isCompositeKey(table) ? decodeCompositeKey(table, rawId) : rawId
  const row = await getRow(table, id)
  if (!row) {
    throw createError({ statusCode: 404, statusMessage: 'Row not found' })
  }
  return { row, columns: await getColumns(table) }
})
