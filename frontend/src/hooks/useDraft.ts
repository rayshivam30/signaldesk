import { useState } from 'react'
import { useAuthStore } from '@/stores/authStore'

// Session-only drafts. Changing text creates a new submission, retrying it reuses the key.
export function useDraft(scope: string) {
  const { user } = useAuthStore()
  const key = ['sd:draft', user?.organizationId, user?.id, scope].join(':')
  const [, refresh] = useState(0)
  const stored = sessionStorage.getItem(key)
  const draft: { body: string; key: string } = stored ? JSON.parse(stored) : { body: '', key: '' }
  function setBody(body: string) {
    if (body) sessionStorage.setItem(key, JSON.stringify({ body, key: crypto.randomUUID() }))
    else sessionStorage.removeItem(key)
    refresh((n) => n + 1)
  }
  return { ...draft, setBody }
}
