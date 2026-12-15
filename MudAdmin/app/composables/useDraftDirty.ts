export function useDraftDirty(state: () => unknown) {
  const baseline = ref('')
  const rawApplied = ref(false)
  const dirty = computed(() => JSON.stringify(state()) !== baseline.value)

  function markLoaded() {
    if (!rawApplied.value) baseline.value = JSON.stringify(state())
    rawApplied.value = false
  }

  function markRaw() {
    rawApplied.value = true
  }

  useDirtyGuard(dirty)
  useStatusText(() => (dirty.value ? 'Modified' : ''))

  return { dirty, markLoaded, markRaw }
}
