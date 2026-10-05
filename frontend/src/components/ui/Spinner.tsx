interface SpinnerProps {
  size?: 20 | 36
}

export function Spinner({ size = 20 }: SpinnerProps) {
  return (
    <span
      role="status"
      aria-label="Loading"
      className={`spinner spinner-${size}`} />
  )
}

export function PageSpinner() {
  return (
    <div className="page-spinner">
      <Spinner size={36} />
      <span className="page-spinner-label">Loading…</span>
    </div>
  )
}
