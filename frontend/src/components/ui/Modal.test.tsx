import { describe, it, expect, vi } from 'vitest'
import { render, screen, fireEvent } from '@testing-library/react'
import { Modal, ConfirmModal } from './Modal'

describe('Modal component', () => {
  it('renders nothing when open is false', () => {
    render(
      <Modal open={false} onClose={vi.fn()} title="Hidden Modal">
        <p>Content</p>
      </Modal>
    )
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('renders title and children when open is true', () => {
    render(
      <Modal open={true} onClose={vi.fn()} title="Edit Ticket">
        <p>Ticket form goes here</p>
      </Modal>
    )
    expect(screen.getByRole('dialog')).toBeInTheDocument()
    expect(screen.getByText('Edit Ticket')).toBeInTheDocument()
    expect(screen.getByText('Ticket form goes here')).toBeInTheDocument()
  })

  it('calls onClose when backdrop is clicked', () => {
    const onClose = vi.fn()
    render(
      <Modal open={true} onClose={onClose} title="Backdrop Test">
        <p>Body</p>
      </Modal>
    )
    const dialog = screen.getByRole('dialog')
    fireEvent.click(dialog)
    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('does not call onClose when panel inner content is clicked', () => {
    const onClose = vi.fn()
    render(
      <Modal open={true} onClose={onClose} title="Click Isolation">
        <p id="inner-content">Inner content</p>
      </Modal>
    )
    fireEvent.click(screen.getByText('Inner content'))
    expect(onClose).not.toHaveBeenCalled()
  })

  it('calls onClose when Escape key is pressed', () => {
    const onClose = vi.fn()
    render(
      <Modal open={true} onClose={onClose} title="Escape Test">
        <p>Body</p>
      </Modal>
    )
    fireEvent.keyDown(window, { key: 'Escape' })
    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('calls onClose when close button is clicked', () => {
    const onClose = vi.fn()
    render(
      <Modal open={true} onClose={onClose} title="Close Button Test">
        <p>Body</p>
      </Modal>
    )
    fireEvent.click(screen.getByRole('button', { name: 'Close' }))
    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('renders custom footer when provided', () => {
    render(
      <Modal open={true} onClose={vi.fn()} title="With Footer" footer={<button>Save</button>}>
        <p>Body</p>
      </Modal>
    )
    expect(screen.getByRole('button', { name: 'Save' })).toBeInTheDocument()
  })
})

describe('ConfirmModal component', () => {
  it('renders title, message, and action buttons', () => {
    render(
      <ConfirmModal
        open={true}
        onClose={vi.fn()}
        onConfirm={vi.fn()}
        title="Delete Ticket"
        message="Are you sure you want to delete this ticket? This cannot be undone."
        confirmLabel="Delete"
      />
    )
    expect(screen.getByText('Delete Ticket')).toBeInTheDocument()
    expect(screen.getByText(/Are you sure/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Delete' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument()
  })

  it('calls onConfirm when confirm button is clicked', () => {
    const onConfirm = vi.fn()
    render(
      <ConfirmModal
        open={true}
        onClose={vi.fn()}
        onConfirm={onConfirm}
        title="Confirm Action"
        message="Proceed?"
      />
    )
    fireEvent.click(screen.getByRole('button', { name: 'Confirm' }))
    expect(onConfirm).toHaveBeenCalledTimes(1)
  })

  it('calls onClose when Cancel is clicked', () => {
    const onClose = vi.fn()
    render(
      <ConfirmModal
        open={true}
        onClose={onClose}
        onConfirm={vi.fn()}
        title="Confirm Action"
        message="Proceed?"
      />
    )
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(onClose).toHaveBeenCalledTimes(1)
  })
})
