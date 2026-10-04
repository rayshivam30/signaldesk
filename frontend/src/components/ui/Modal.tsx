import type { ReactNode } from 'react'
import { useEffect } from 'react'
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
  // Close on Escape
  useEffect(() => {
    if (!open) return
    const handler = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', handler)
    return () => window.removeEventListener('keydown', handler)
  }, [open, onClose])

  if (!open) return null

  return (
    <div
      role="dialog"
      aria-modal="true"
      onClick={onClose}
     className="sd-style-9242e757">
      <div
        onClick={(e) => e.stopPropagation()}
       className={`sd-style-a977fc5d modal-panel modal-width-${width}`}>
        {/* Header */}
        <div className="sd-style-af5180bf">
          <h3 className="sd-style-ffcb31e7">{title}</h3>
          <button
            onClick={onClose}
            aria-label="Close"
           className="sd-style-8ace5c53 modal-close">
            ✕
          </button>
        </div>

        {/* Body */}
        <div className="sd-style-f51291f5">
          {children}
        </div>

        {/* Footer */}
        {footer && (
          <div className="sd-style-019b1b0c">
            {footer}
          </div>
        )}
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

export function ConfirmModal({ open, onClose, onConfirm, title, message, confirmLabel = 'Confirm', loading }: ConfirmModalProps) {
  return (
    <Modal open={open} onClose={onClose} title={title} width={420}
      footer={
        <>
          <Button variant="secondary" size="sm" onClick={onClose}>Cancel</Button>
          <Button variant="danger" size="sm" loading={loading} onClick={onConfirm}>{confirmLabel}</Button>
        </>
      }
    >
      <p className="sd-style-9dd0685f">{message}</p>
    </Modal>
  )
}
