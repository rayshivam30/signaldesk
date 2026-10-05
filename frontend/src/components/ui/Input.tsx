import { useId } from 'react'
import type { InputHTMLAttributes, TextareaHTMLAttributes } from 'react'

interface InputProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'style'> {
  label?: string
  error?: string
  hint?: string
}

interface TextAreaProps extends Omit<TextareaHTMLAttributes<HTMLTextAreaElement>, 'style'> {
  label?: string
  error?: string
  rows?: number
}

interface SelectProps {
  id?: string
  label?: string
  error?: string
  value: string
  onChange: (val: string) => void
  options: { value: string; label: string }[]
  placeholder?: string
}

export function Input({ label, error, hint, className, ...rest }: InputProps) {
  const generatedId = useId()
  const id = rest.id ?? generatedId
  return (
    <div className="field-group">
      {label && <label htmlFor={id} className="field-label">{label}</label>}
      <input
        id={id}
        className={`field-control${error ? ' has-error' : ''}${className ? ` ${className}` : ''}`}
        {...rest}
      />
      {error && <span role="alert" className="field-error">{error}</span>}
      {hint && !error && <span className="field-hint">{hint}</span>}
    </div>
  )
}

export function TextArea({ label, error, rows = 4, className, ...rest }: TextAreaProps) {
  const generatedId = useId()
  const id = rest.id ?? generatedId
  return (
    <div className="field-group">
      {label && <label htmlFor={id} className="field-label">{label}</label>}
      <textarea
        id={id}
        rows={rows}
        className={`field-control field-textarea${error ? ' has-error' : ''}${className ? ` ${className}` : ''}`}
        {...rest}
      />
      {error && <span role="alert" className="field-error">{error}</span>}
    </div>
  )
}

export function Select({ id, label, error, value, onChange, options, placeholder }: SelectProps) {
  const generatedId = useId()
  const selectId = id ?? generatedId
  return (
    <div className="field-group">
      {label && <label htmlFor={selectId} className="field-label">{label}</label>}
      <select
        id={selectId}
        aria-label={label ? undefined : 'Select filter'}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        className={`field-control field-select${error ? ' has-error' : ''}`}>
        {placeholder && <option value="">{placeholder}</option>}
        {options.map((o) => (
          <option key={o.value} value={o.value}>{o.label}</option>
        ))}
      </select>
      {error && <span role="alert" className="field-error">{error}</span>}
    </div>
  )
}
