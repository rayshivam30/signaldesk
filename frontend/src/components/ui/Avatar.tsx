import { initials } from '@/utils/format'

interface AvatarProps {
  name: string
  size?: number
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
  return (
    <span
      aria-label={name}
      title={name}
      style={{
        display: 'inline-flex',
        alignItems: 'center',
        justifyContent: 'center',
        width: size,
        height: size,
        borderRadius: '50%',
        background: `${bg}28`,
        border: `2px solid ${bg}50`,
        color: bg,
        fontSize: size * 0.38,
        fontWeight: 700,
        flexShrink: 0,
        letterSpacing: '0.02em',
        userSelect: 'none',
      }}
    >
      {initials(name)}
    </span>
  )
}
