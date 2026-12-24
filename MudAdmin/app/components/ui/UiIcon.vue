<script setup lang="ts">
const props = withDefaults(defineProps<{
  name: string
  size?: number
}>(), {
  size: 16,
})

const DOC = `<path fill="#ffffff" stroke="#000000" d="M3.5 1.5h6l3 3v10h-9z"/><path fill="#c0c0c0" d="M9 1h1l3 3v1H9z"/><path fill="none" stroke="#000000" d="M9.5 1.5v3h3"/>`

const ICONS: Record<string, [number, string]> = {
  computer: [16, `<path fill="#000000" d="M1 1h14v1H1zM1 2h1v9H1zM14 2h1v9h-1zM1 10h14v1H1z"/><path fill="#c0c0c0" d="M2 2h12v8H2z"/><path fill="#008080" d="M3 3h10v6H3z"/><path fill="#00ffff" d="M4 4h2v1H4zM4 5h1v1H4z"/><path fill="#808080" d="M7 11h2v2H7z"/><path fill="#404040" d="M4 13h8v2H4z"/><path fill="#c0c0c0" d="M5 13h6v1H5z"/>`],
  chart: [16, `<path fill="#ffffff" stroke="#000000" d="M1.5 2.5h13v11h-13z"/><path fill="#000080" d="M3 9h2v3H3z"/><path fill="#008000" d="M6 6h2v6H6z"/><path fill="#800000" d="M9 4h2v8H9z"/><path fill="#808000" d="M12 8h2v4h-2z"/>`],
  globe: [16, `<circle cx="8" cy="8" r="6.5" fill="#008080" stroke="#000000"/><path fill="#00ff00" d="M3 3h3v1h1v2H6v1H5v2H3V8H2V5h1zM10 2h2v1h1v3h-1v1h-1V6h-1V4h1zM9 10h2v1h1v2h-2v1H8v-1h1z"/><path fill="none" stroke="#000000" stroke-width=".5" d="M1.5 8h13M8 1.5c-3.5 3.5-3.5 9.5 0 13M8 1.5c3.5 3.5 3.5 9.5 0 13"/>`],
  folder: [16, `<path fill="#000000" d="M1 3h5l1 1h8v10H1z"/><path fill="#ffff00" d="M2 5h12v8H2zM2 4h4l1 1H2z"/><path fill="#ffffff" d="M2 5h12v1H2z"/>`],
  folderOpen: [16, `<path fill="#000000" d="M1 3h5l1 1h8v5h1v6H1z"/><path fill="#ffff00" d="M2 5h12v4H2zM2 4h4l1 1H2z"/><path fill="#ffffff" d="M2 5h12v1H2z"/><path fill="#ffff00" d="M2 9h13l-2 5H1z"/><path fill="#fff" d="M2 9h13v1H2z"/>`],
  tree: [16, `<path fill="#000000" d="M3 6h1v8H3zM4 8h3v1H4zM4 13h3v1h4z"/><rect x="1" y="2" width="5" height="4" fill="#c0c0c0" stroke="#000000"/><rect x="7" y="6" width="8" height="5" fill="#ffff00" stroke="#000000"/><rect x="7" y="12" width="8" height="3" fill="#ffffff" stroke="#000000"/>`],
  document: [16, `${DOC}<path stroke="#000000" fill="none" d="M5.5 6.5h5M5.5 8.5h5M5.5 10.5h5M5.5 12.5h3"/>`],
  map: [16, `<path fill="#ffffff" stroke="#000000" d="M1.5 3.5l4.5-2 4.5 2 4.5-2v12l-4.5 2-4.5-2-4.5 2z"/><path fill="#00ff00" d="M3 6h2v2H3zM9 10h2v2H9z"/><path fill="#008080" d="M11 5h2v2h-2z"/><path fill="none" stroke="#808080" d="M6 1.5v12M10 3.5v12"/>`],
  palette: [16, `<ellipse cx="8" cy="9" rx="6.5" ry="5" fill="#c0c0c0" stroke="#000000"/><circle cx="5" cy="7" r="1.2" fill="#ff0000"/><circle cx="8" cy="6" r="1.2" fill="#ffff00"/><circle cx="11" cy="7" r="1.2" fill="#00ff00"/><circle cx="6" cy="10.5" r="1.2" fill="#0000ff"/><ellipse cx="11" cy="10.5" rx="1.6" ry="1.1" fill="#ffffff" stroke="#000000"/>`],
  script: [16, `${DOC}<path fill="#008000" d="M5 6h3v1H5zM5 8h4v1H5zM5 10h2v1H5z"/><path fill="#ffff00" d="M11 8h2v2h-2zM11 14h2v2h-2zM8 11h2v2H8zM14 11h2v2h-2zM10 10h4v4h-4z"/><path fill="none" stroke="#000000" d="M10.5 10.5h3v3h-3zM12 8.5v2M12 13.5v2M8.5 12h2M13.5 12h2"/><rect x="11.5" y="11.5" width="1" height="1" fill="#000000"/>`],
  database: [16, `<path fill="#c0c0c0" stroke="#000000" d="M2.5 3.5v9c0 1.2 2.5 2 5.5 2s5.5-.8 5.5-2v-9z"/><ellipse cx="8" cy="3.5" rx="5.5" ry="2" fill="#dfdfdf" stroke="#000000"/><path fill="none" stroke="#808080" d="M2.5 6.5c0 1.2 2.5 2 5.5 2s5.5-.8 5.5-2M2.5 9.5c0 1.2 2.5 2 5.5 2s5.5-.8 5.5-2"/>`],
  floppy: [16, `<path fill="#000080" stroke="#000000" d="M2.5 2.5h10l2 2v10h-12z"/><path fill="#c0c0c0" d="M5 3h5v4H5z"/><path fill="#000000" d="M8 3h1v3H8z"/><path fill="#ffffff" d="M4 9h8v5H4z"/><path fill="none" stroke="#808080" d="M5.5 11h5M5.5 13h3"/>`],
  terminal: [16, `<path fill="#c0c0c0" stroke="#000000" d="M1.5 2.5h13v10h-13z"/><path fill="#000000" d="M2.5 3.5h11v8h-11z"/><path fill="#ffffff" d="M4 5h2v1H4zM4 6h1v2H4zM4 8h2v1H4zM7 5h1v1H7zM7 7h1v1H7zM9 8h3v1H9z"/><path fill="#808080" d="M6 13h4v1H6zM4 14h8v1H4z"/>`],
  grid: [16, `<path fill="#ffffff" stroke="#000000" d="M1.5 2.5h13v11h-13z"/><path fill="#000080" d="M2 3h12v3H2z"/><path fill="none" stroke="#808080" d="M1.5 9.5h13M5.5 3v10M9.5 3v10"/>`],
  gear: [16, `<path fill="#c0c0c0" stroke="#000000" d="M7 1h2v2H7zM7 13h2v2H7zM1 7h2v2H1zM13 7h2v2h-2z"/><circle cx="8" cy="8" r="4.5" fill="#c0c0c0" stroke="#000000"/><circle cx="8" cy="8" r="1.5" fill="#ffffff" stroke="#000000"/>`],
  box: [16, `<path fill="#ffff00" stroke="#000000" d="M1.5 6L8 2.5 14.5 6 8 9.5z"/><path fill="#c0c0c0" stroke="#000000" d="M1.5 6l6.5 3.5v4L1.5 10z"/><path fill="#808080" stroke="#000000" d="M14.5 6L8 9.5v4l6.5-3.5z"/>`],
  close: [8, `<path d="M1 1l6 6M7 1L1 7" stroke="#ffffff" stroke-width="2" transform="translate(0 1)"/><path d="M1 1l6 6M7 1L1 7" stroke="#000000" stroke-width="1.5"/>`],
  error: [32, `<circle cx="16" cy="16" r="14" fill="#ff0000" stroke="#000000"/><path d="M9 9l14 14M23 9L9 23" stroke="#ffffff" stroke-width="4"/>`],
  warning: [32, `<path d="M16 2l14.5 27h-29z" fill="#ffff00" stroke="#000000"/><rect x="14.5" y="11" width="3" height="10" fill="#000000"/><rect x="14.5" y="24" width="3" height="3" fill="#000000"/>`],
  info: [32, `<path d="M5 4h22v17H14l-6 6v-6H5z" fill="#ffffff" stroke="#000000"/><rect x="15" y="9" width="2.5" height="2.5" fill="#0000ff"/><rect x="15" y="13.5" width="2.5" height="5.5" fill="#0000ff"/>`],
  question: [32, `<path d="M5 4h22v17H14l-6 6v-6H5z" fill="#ffffff" stroke="#000000"/><text x="16" y="19.5" text-anchor="middle" font-family="Tahoma, sans-serif" font-size="15" font-weight="bold" fill="#0000ff">?</text>`],
  key: [32, `<g transform="rotate(-45 16 16)"><path fill="#ffff00" stroke="#000000" d="M14 12h4v16h-4z"/><path fill="#ffff00" stroke="#000000" d="M18 22h4v3h-4zM18 27h6v2h-6z"/><circle cx="16" cy="8" r="6" fill="#ffff00" stroke="#000000"/><circle cx="16" cy="8" r="2.5" fill="#c0c0c0" stroke="#000000"/></g>`],
  lock: [16, `<path fill="none" stroke="#000000" d="M5 7.5V5a3 3 0 0 1 6 0v2.5"/><path fill="none" stroke="#808080" d="M6 7.5V5a2 2 0 0 1 4 0v2.5"/><rect x="2.5" y="7.5" width="11" height="7" fill="#ffff00" stroke="#000000"/><rect x="7" y="10" width="2" height="3" fill="#000000"/>`],
}

const icon = computed(() => ICONS[props.name] ?? ICONS.document!)
const box = computed(() => icon.value[0])
const crisp = computed(() => box.value === 16)
</script>

<template>
  <svg
    class="shrink-0"
    :width="size"
    :height="size"
    :viewBox="`0 0 ${box} ${box}`"
    :shape-rendering="crisp ? 'crispEdges' : 'auto'"
    aria-hidden="true"
    v-html="icon[1]"
  />
</template>
