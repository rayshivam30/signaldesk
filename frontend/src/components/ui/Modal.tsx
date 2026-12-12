import type { ReactNode } from 'react'
import { useEffect, useId, useRef } from 'react'
import { Button } from './Button'

interface ModalProps {
  open: boolean
  onClose: () => void
  title: string
  children: ReactNode
  width?: 420 | 520 | 720 | 760
  footer?: ReactNode
}

export function Modal({ open, onClose, title, children, width = 520, footer }: ModalProps) {
  const label = useId()
  const dialog = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!open) return
    const before = document.activeElement
    const node = dialog.current
    const controls = () =>
      node?.querySelectorAll<HTMLElement>(
        'button:enabled,input:enabled,select:enabled,textarea:enabled,a[href]',
      )
    const initial =
      node?.querySelector<HTMLElement>('input:enabled,textarea:enabled,select:enabled') ?? controls()?.[0]
    initial?.focus()
    const trap = (event: KeyboardEvent) => {
      if (event.key !== 'Tab') return
      const list = controls()
      if (!list?.length) return
      const first = list[0]
      const last = list[list.length - 1]
      if (event.shiftKey && document.activeElement === first) {
        event.preventDefault()
        last.focus()
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault()
        first.focus()
      }
    }
    window.addEventListener('keydown', trap)
    return () => {
      window.removeEventListener('keydown', trap)
      if (before instanceof HTMLElement) before.focus()
    }
  }, [open])
  useEffect(() => {
    if (!open) return
    const handler = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose()
    }
    window.addEventListener('keydown', handler)
    return () => window.removeEventListener('keydown', handler)
  }, [open, onClose])

  if (!open) return null

  return (
    <div
      role="dialog"
      ref={dialog}
      aria-labelledby={label}
      aria-modal="true"
      onClick={onClose}
      className="modal-backdrop"
    >
      <div onClick={(e) => e.stopPropagation()} className={`modal-panel modal-width-${width}`}>
        <div className="modal-header">
          <h3 id={label} className="modal-title">
            {title}
          </h3>
          <button onClick={onClose} aria-label="Close" className="modal-close">
            ✕
          </button>
        </div>
        <div className="modal-body">{children}</div>
        {footer && <div className="modal-footer">{footer}</div>}
      </div>
    </div>
  )
}

interface ConfirmModalProps {
  open: boolean
  onClose: () => void
  onConfirm: () => void
  title: string
  message: string
  confirmLabel?: string
  loading?: boolean
}

export function ConfirmModal({
  open,
  onClose,
  onConfirm,
  title,
  message,
  confirmLabel = 'Confirm',
  loading,
}: ConfirmModalProps) {
  return (
    <Modal
      open={open}
      onClose={onClose}
      title={title}
      width={420}
      footer={
        <>
          <Button variant="secondary" size="sm" onClick={onClose}>
            Cancel
          </Button>
          <Button variant="danger" size="sm" loading={loading} onClick={onConfirm}>
            {confirmLabel}
          </Button>
        </>
      }
    >
      <p className="modal-confirm-message">{message}</p>
    </Modal>
  )
}
