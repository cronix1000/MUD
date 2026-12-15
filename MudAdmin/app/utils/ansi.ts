export interface AnsiColor {
  code: string
  label: string
  css: string
  foreground: string
}

export const ANSI_COLORS: AnsiColor[] = [
  { code: '&x', label: 'Black', css: '#a3a3a3', foreground: '#000000' },
  { code: '&r', label: 'Red', css: '#ef4444', foreground: '#ef4444' },
  { code: '&g', label: 'Green', css: '#22c55e', foreground: '#22c55e' },
  { code: '&y', label: 'Yellow', css: '#eab308', foreground: '#eab308' },
  { code: '&b', label: 'Blue', css: '#3b82f6', foreground: '#3b82f6' },
  { code: '&m', label: 'Magenta', css: '#a855f7', foreground: '#a855f7' },
  { code: '&c', label: 'Cyan', css: '#06b6d4', foreground: '#06b6d4' },
  { code: '&w', label: 'White (reset)', css: '#f5f5f5', foreground: '#f5f5f5' },
  { code: '&X', label: 'Gray', css: '#a3a3a3', foreground: '#8b8b8b' },
  { code: '&R', label: 'Bright Red', css: '#fca5a5', foreground: '#fca5a5' },
  { code: '&G', label: 'Bright Green', css: '#86efac', foreground: '#86efac' },
  { code: '&Y', label: 'Bright Yellow', css: '#fde68a', foreground: '#fde68a' },
  { code: '&B', label: 'Bright Blue', css: '#93c5fd', foreground: '#93c5fd' },
  { code: '&M', label: 'Bright Magenta', css: '#d8b4fe', foreground: '#d8b4fe' },
  { code: '&C', label: 'Bright Cyan', css: '#67e8f9', foreground: '#67e8f9' },
  { code: '&W', label: 'Bright White', css: '#ffffff', foreground: '#ffffff' },
  { code: '&D', label: 'Dark Gray', css: '#a3a3a3', foreground: '#525252' },
  { code: '&n', label: 'Brown', css: '#a3a3a3', foreground: '#92400e' },
  { code: '&o', label: 'Orange', css: '#a3a3a3', foreground: '#f97316' },
  { code: '&p', label: 'Pink', css: '#a3a3a3', foreground: '#ec4899' },
  { code: '&#228B22', label: 'Forest Green', css: '#228B22', foreground: '#228B22' },
  { code: '&#4CAF50', label: 'Leaf Green', css: '#4CAF50', foreground: '#4CAF50' },
  { code: '&#8FBC8F', label: 'Sage', css: '#8FBC8F', foreground: '#8FBC8F' },
  { code: '&#6B4423', label: 'Bark Brown', css: '#6B4423', foreground: '#B5651D' },
  { code: '&#CD853F', label: 'Peru/Tan', css: '#CD853F', foreground: '#CD853F' },
  { code: '&#DAA520', label: 'Goldenrod', css: '#DAA520', foreground: '#DAA520' },
  { code: '&#B8860B', label: 'Dark Gold', css: '#B8860B', foreground: '#B8860B' },
  { code: '&#C0C0C0', label: 'Silver', css: '#C0C0C0', foreground: '#C0C0C0' },
  { code: '&#7C7C7C', label: 'Slate', css: '#7C7C7C', foreground: '#9CA3AF' },
  { code: '&#4682B4', label: 'Steel Blue', css: '#4682B4', foreground: '#4682B4' },
  { code: '&#5F9EA0', label: 'Cadet Teal', css: '#5F9EA0', foreground: '#5F9EA0' },
  { code: '&#9370DB', label: 'Medium Purple', css: '#9370DB', foreground: '#9370DB' },
  { code: '&#FF6347', label: 'Tomato', css: '#FF6347', foreground: '#FF6347' },
  { code: '&#DC143C', label: 'Crimson', css: '#DC143C', foreground: '#DC143C' },
  { code: '&#ADD8E6', label: 'Ice Blue', css: '#ADD8E6', foreground: '#ADD8E6' },
  { code: '&#E6E6FA', label: 'Lavender', css: '#E6E6FA', foreground: '#E6E6FA' },
  { code: '&#98FB98', label: 'Pale Green', css: '#98FB98', foreground: '#98FB98' },
  { code: '&#FFB347', label: 'Peach', css: '#FFB347', foreground: '#FFB347' },
]

export interface AnsiBgColor {
  code: string
  label: string
  css: string
}

export const ANSI_BG_COLORS: AnsiBgColor[] = [
  { code: '', label: '— none —', css: 'transparent' },
  { code: '{x', label: 'Black bg', css: '#000000' },
  { code: '{r', label: 'Red bg', css: '#7f1d1d' },
  { code: '{g', label: 'Green bg', css: '#14532d' },
  { code: '{y', label: 'Yellow bg', css: '#713f12' },
  { code: '{b', label: 'Blue bg', css: '#1e3a8a' },
  { code: '{m', label: 'Magenta bg', css: '#581c87' },
  { code: '{c', label: 'Cyan bg', css: '#164e63' },
  { code: '{w', label: 'White bg', css: '#e5e5e5' },
  { code: '{X', label: 'Gray bg', css: '#4b5563' },
  { code: '{R', label: 'Bright Red bg', css: '#ef4444' },
  { code: '{G', label: 'Bright Green bg', css: '#22c55e' },
  { code: '{Y', label: 'Bright Yellow bg', css: '#eab308' },
  { code: '{B', label: 'Bright Blue bg', css: '#3b82f6' },
  { code: '{M', label: 'Bright Magenta bg', css: '#a855f7' },
  { code: '{C', label: 'Bright Cyan bg', css: '#06b6d4' },
  { code: '{W', label: 'Bright White bg', css: '#f5f5f5' },
  { code: '{#1B4D3E', label: 'Deep Forest bg', css: '#1B4D3E' },
  { code: '{#2F4F4F', label: 'Dark Slate bg', css: '#2F4F4F' },
  { code: '{#3E2C1C', label: 'Soil bg', css: '#3E2C1C' },
  { code: '{#191970', label: 'Midnight bg', css: '#191970' },
  { code: '{#4B0082', label: 'Indigo bg', css: '#4B0082' },
  { code: '{#8B0000', label: 'Dark Red bg', css: '#8B0000' },
  { code: '{#556B2F', label: 'Olive bg', css: '#556B2F' },
  { code: '{#708090', label: 'Slate bg', css: '#708090' },
]

const ANSI_MAP = new Map(ANSI_COLORS.map((c) => [c.code, c]))
const ANSI_BG_MAP = new Map(ANSI_BG_COLORS.map((c) => [c.code, c]))

const TRUECOLOR_FG = /^&#([0-9a-fA-F]{6})$/
const TRUECOLOR_BG = /^\{#([0-9a-fA-F]{6})$/

function isTrueColorFg(code: string): boolean {
  return TRUECOLOR_FG.test(code)
}

export function ansiToCss(code: string | null | undefined): string {
  if (!code) return '#d4d4d4'
  const m = TRUECOLOR_FG.exec(code)
  if (m) return `#${m[1]}`
  const c = ANSI_MAP.get(code)
  return c ? c.css : '#d4d4d4'
}

export function ansiToForeground(code: string | null | undefined): string {
  if (!code) return '#d4d4d4'
  const m = TRUECOLOR_FG.exec(code)
  if (m) return `#${m[1]}`
  const c = ANSI_MAP.get(code)
  return c ? c.foreground : '#d4d4d4'
}

export function ansiBgToCss(code: string | null | undefined): string | null {
  if (!code) return null
  const m = TRUECOLOR_BG.exec(code)
  if (m) return `#${m[1]}`
  const c = ANSI_BG_MAP.get(code)
  return c && c.css !== 'transparent' ? c.css : null
}

export function isTrueColorCode(code: string | null | undefined): boolean {
  if (!code) return false
  return isTrueColorFg(code) || TRUECOLOR_BG.test(code)
}

export function findAnsiByCode(code: string | null | undefined): AnsiColor | null {
  if (!code) return null
  return ANSI_MAP.get(code) ?? null
}

export function tilePreviewStyle(fg: string | null | undefined, bg: string | null | undefined): { color: string; backgroundColor: string } {
  return {
    color: ansiToCss(fg),
    backgroundColor: ansiBgToCss(bg) ?? '#1a1a1a',
  }
}
