export function useStatusText(source: () => string) {
  const text = useState<string>('status-text', () => '')
  watchEffect(() => {
    text.value = source()
  })
  onScopeDispose(() => {
    text.value = ''
  })
}
