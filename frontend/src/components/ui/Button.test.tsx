import { describe, it, expect, vi } from 'vitest'
import { render, screen, fireEvent } from '@testing-library/react'
import { Button } from './Button'

describe('Button component', () => {
  it('renders children with default primary variant', () => {
    render(<Button>Click Me</Button>)
    const button = screen.getByRole('button', { name: 'Click Me' })
    expect(button).toBeInTheDocument()
    expect(button.className).toContain('variant-primary')
    expect(button.className).toContain('size-md')
  })

  it('applies variant and size classes properly', () => {
    render(<Button variant="danger" size="sm">Delete</Button>)
    const button = screen.getByRole('button', { name: 'Delete' })
    expect(button.className).toContain('variant-danger')
    expect(button.className).toContain('size-sm')
  })

  it('disables the button and shows spinner when loading', () => {
    render(<Button loading>Save Changes</Button>)
    const button = screen.getByRole('button')
    expect(button).toBeDisabled()
    // Spinner element should exist inside the button when loading
    expect(button.querySelector('[aria-hidden="true"], .btn-spinner, span')).toBeTruthy()
  })

  it('fires onClick callback when clicked', () => {
    const handleClick = vi.fn()
    render(<Button onClick={handleClick}>Submit</Button>)
    const button = screen.getByRole('button', { name: 'Submit' })
    fireEvent.click(button)
    expect(handleClick).toHaveBeenCalledTimes(1)
  })

  it('does not fire onClick when disabled', () => {
    const handleClick = vi.fn()
    render(<Button disabled onClick={handleClick}>Disabled</Button>)
    const button = screen.getByRole('button', { name: 'Disabled' })
    fireEvent.click(button)
    expect(handleClick).not.toHaveBeenCalled()
  })
})
