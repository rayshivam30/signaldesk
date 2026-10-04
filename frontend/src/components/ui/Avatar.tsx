import { initials } from '@/utils/format'

interface AvatarProps {
  name: string
  size?: 26 | 32
  color?: string
}

const COLORS = [
  '#7c3aed', '#0284c7', '#059669', '#d97706',
  '#dc2626', '#7c3aed', '#0891b2', '#65a30d',
]

function colorForName(name: string): string {
  let hash = 0
  for (let i = 0; i < name.length; i++) hash += name.charCodeAt(i)
  return COLORS[hash % COLORS.length]
}

export function Avatar({ name, size = 32, color }: AvatarProps) {
  const bg = color ?? colorForName(name)
  const tone = Math.max(0, COLORS.indexOf(bg))
  return (
    <span
      aria-label={name}
      title={name}
     className={`sd-style-94f6eccc avatar avatar-${size} avatar-tone-${tone}`}>
      {initials(name)}
    </span>
  )
}
