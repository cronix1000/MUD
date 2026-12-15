import type { MaybeRefOrGetter } from 'vue'

interface Guard {
  dirty: () => boolean
}

export interface LeaveConfirmOptions {
  title: string
  body?: string
  confirmLabel?: string
  cancelLabel?: string
  danger?: boolean
}

const guards = new Set<Guard>()
let ask: ((opts: LeaveConfirmOptions) => Promise<boolean>) | null = null

export function useDirtyGuard(dirty: MaybeRefOrGetter<boolean>) {
  const isDirty = () => toValue(dirty) === true
  const guard = { dirty: isDirty }
  guards.add(guard)
  onScopeDispose(() => guards.delete(guard))

  const onBeforeUnload = (e: BeforeUnloadEvent) => {
    if (!isDirty()) return
    e.preventDefault()
    e.returnValue = ''
  }
  onMounted(() => window.addEventListener('beforeunload', onBeforeUnload))
  onBeforeUnmount(() => window.removeEventListener('beforeunload', onBeforeUnload))
}

export function registerLeaveConfirm(fn: (opts: LeaveConfirmOptions) => Promise<boolean>) {
  ask = fn
}

export function hasUnsavedChanges() {
  for (const g of guards) {
    try {
      if (g.dirty()) return true
    } catch {
      return false
    }
  }
  return false
}

export async function confirmLeave(): Promise<boolean> {
  if (!hasUnsavedChanges()) return true
  let ok = false
  try {
    ok = ask
      ? await ask({ title: 'MudAdmin', body: 'You have edits that have not been saved. Discard them?', confirmLabel: 'Discard', cancelLabel: 'Stay', danger: true })
      : window.confirm('Discard unsaved changes?')
  } catch {
    ok = false
  }
  if (ok) guards.clear()
  return ok
}
