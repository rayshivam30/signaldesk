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
    <div className="sd-style-28e216c7">
      {label && <label htmlFor={id} className="field-label">{label}</label>}
      <input
        id={id}
        className={`field-control${error ? ' has-error' : ''}${className ? ` ${className}` : ''}`}
        {...rest}
      />
      {error && <span role="alert" className="sd-style-97ae2336">{error}</span>}
      {hint && !error && <span className="sd-style-bd69e921">{hint}</span>}
    </div>
  )
}

export function TextArea({ label, error, rows = 4, className, ...rest }: TextAreaProps) {
  const generatedId = useId()
  const id = rest.id ?? generatedId
  return (
    <div className="sd-style-28e216c7">
      {label && <label htmlFor={id} className="field-label">{label}</label>}
      <textarea
        id={id}
        rows={rows}
        className={`sd-style-f2d78efb field-control${error ? ' has-error' : ''}${className ? ` ${className}` : ''}`}
        {...rest}
      />
      {error && <span role="alert" className="sd-style-97ae2336">{error}</span>}
    </div>
  )
}

export function Select({ id, label, error, value, onChange, options, placeholder }: SelectProps) {
  const generatedId = useId()
  const selectId = id ?? generatedId
  return (
    <div className="sd-style-28e216c7">
      {label && <label htmlFor={selectId} className="field-label">{label}</label>}
      <select
        id={selectId}
        aria-label={label ? undefined : 'Select filter'}
        value={value}
        onChange={(e) => onChange(e.target.value)}
       className={`sd-style-3b6a3a65 field-control${error ? ' has-error' : ''}`}>
        {placeholder && <option value="">{placeholder}</option>}
        {options.map((o) => (
          <option key={o.value} value={o.value}>{o.label}</option>
        ))}
      </select>
      {error && <span role="alert" className="sd-style-97ae2336">{error}</span>}
    </div>
  )
}
