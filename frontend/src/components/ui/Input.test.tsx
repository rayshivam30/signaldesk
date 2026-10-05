import { describe, it, expect, vi } from 'vitest'
import { render, screen, fireEvent } from '@testing-library/react'
import { Input } from './Input'

describe('Input component', () => {
  it('renders input with label and helper text', () => {
    render(
      <Input
        label="Organization Slug"
        hint="Unique lowercase identifier"
        placeholder="e.g. acme-corp"
      />
    )
    expect(screen.getByText('Organization Slug')).toBeInTheDocument()
    expect(screen.getByText('Unique lowercase identifier')).toBeInTheDocument()
    expect(screen.getByPlaceholderText('e.g. acme-corp')).toBeInTheDocument()
  })

  it('displays error message and applies error styling', () => {
    render(
      <Input
        label="Email"
        error="A valid email address is required."
      />
    )
    const errorEl = screen.getByRole('alert')
    expect(errorEl).toHaveTextContent('A valid email address is required.')
    const input = screen.getByRole('textbox')
    expect(input.className).toContain('has-error')
  })

  it('handles value changes through onChange handler', () => {
    const handleChange = vi.fn()
    render(<Input label="Name" onChange={handleChange} />)
    const input = screen.getByRole('textbox')
    fireEvent.change(input, { target: { value: 'Jane Doe' } })
    expect(handleChange).toHaveBeenCalled()
  })
})
