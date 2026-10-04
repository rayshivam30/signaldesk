interface SpinnerProps {
  size?: 20 | 36
}

export function Spinner({ size = 20 }: SpinnerProps) {
  return (
    <span
      role="status"
      aria-label="Loading"
     className={`sd-style-6081c47b spinner spinner-${size}`} />
  )
}

export function PageSpinner() {
  return (
    <div className="sd-style-03919844">
      <Spinner size={36} />
      <span className="sd-style-335de8f2">Loading…</span>
    </div>
  )
}
