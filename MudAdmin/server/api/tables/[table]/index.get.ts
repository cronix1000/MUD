import { assertTable, getColumns, listRows } from '../../../utils/db'

export default defineEventHandler(async (event) => {
  const table = getRouterParam(event, 'table')!
  assertTable(table)
  const query = getQuery(event)
  const limit = Math.min(Number(query.limit ?? 100) || 100, 500)
  const offset = Math.max(Number(query.offset ?? 0) || 0, 0)
  const q = String(query.q ?? '').trim()
  const cols = await getColumns(table)
  const { rows, total } = await listRows(table, limit, offset, q)
  return { table, columns: cols, rows, limit, offset, total }
})
