import type { InputHTMLAttributes, TextareaHTMLAttributes } from 'react'

interface InputProps extends InputHTMLAttributes<HTMLInputElement> {
  label?: string
  error?: string
  hint?: string
}

interface TextAreaProps extends TextareaHTMLAttributes<HTMLTextAreaElement> {
  label?: string
  error?: string
  rows?: number
}

interface SelectProps {
  label?: string
  error?: string
  value: string
  onChange: (val: string) => void
  options: { value: string; label: string }[]
  placeholder?: string
}

const fieldBase: object = {
  width: '100%',
  padding: '9px 13px',
  fontSize: '0.875rem',
  fontFamily: 'inherit',
  background: 'rgba(255,255,255,0.04)',
  border: '1px solid var(--border-default)',
  borderRadius: 'var(--radius-sm)',
  color: 'var(--text-primary)',
  outline: 'none',
  transition: 'border-color var(--t-fast), box-shadow var(--t-fast)',
}

const labelStyle: object = {
  display: 'block',
  fontSize: '0.8rem',
  fontWeight: 600,
  color: 'var(--text-secondary)',
  marginBottom: '5px',
  letterSpacing: '0.02em',
}

export function Input({ label, error, hint, style, ...rest }: InputProps) {
  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '4px' }}>
      {label && <label style={labelStyle}>{label}</label>}
      <input
        style={{
          ...fieldBase,
          borderColor: error ? 'var(--status-escalated-color)' : undefined,
          ...style,
        }}
        onFocus={(e) => {
          e.currentTarget.style.borderColor = 'var(--border-focus)'
          e.currentTarget.style.boxShadow = '0 0 0 3px var(--accent-light)'
        }}
        onBlur={(e) => {
          e.currentTarget.style.borderColor = error ? 'var(--status-escalated-color)' : 'var(--border-default)'
          e.currentTarget.style.boxShadow = 'none'
        }}
        {...rest}
      />
      {error && <span style={{ fontSize: '0.76rem', color: 'var(--status-escalated-color)' }}>{error}</span>}
      {hint && !error && <span style={{ fontSize: '0.76rem', color: 'var(--text-muted)' }}>{hint}</span>}
    </div>
  )
}

export function TextArea({ label, error, rows = 4, style, ...rest }: TextAreaProps) {
  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '4px' }}>
      {label && <label style={labelStyle}>{label}</label>}
      <textarea
        rows={rows}
        style={{
          ...fieldBase,
          resize: 'vertical',
          borderColor: error ? 'var(--status-escalated-color)' : undefined,
          lineHeight: 1.6,
          ...style,
        }}
        onFocus={(e) => {
          e.currentTarget.style.borderColor = 'var(--border-focus)'
          e.currentTarget.style.boxShadow = '0 0 0 3px var(--accent-light)'
        }}
        onBlur={(e) => {
          e.currentTarget.style.borderColor = error ? 'var(--status-escalated-color)' : 'var(--border-default)'
          e.currentTarget.style.boxShadow = 'none'
        }}
        {...rest}
      />
      {error && <span style={{ fontSize: '0.76rem', color: 'var(--status-escalated-color)' }}>{error}</span>}
    </div>
  )
}

export function Select({ label, error, value, onChange, options, placeholder }: SelectProps) {
  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '4px' }}>
      {label && <label style={labelStyle}>{label}</label>}
      <select
        value={value}
        onChange={(e) => onChange(e.target.value)}
        style={{
          ...fieldBase,
          cursor: 'pointer',
          borderColor: error ? 'var(--status-escalated-color)' : undefined,
        }}
      >
        {placeholder && <option value="">{placeholder}</option>}
        {options.map((o) => (
          <option key={o.value} value={o.value}>{o.label}</option>
        ))}
      </select>
      {error && <span style={{ fontSize: '0.76rem', color: 'var(--status-escalated-color)' }}>{error}</span>}
    </div>
  )
}
