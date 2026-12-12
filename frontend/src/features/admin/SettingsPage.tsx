import { useState } from 'react'
import { useMutation, useQuery } from '@tanstack/react-query'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { Button } from '@/components/ui/Button'
import { Input } from '@/components/ui/Input'
import { apiClient } from '@/api/client'
import { orgSettingsApi } from '@/api/orgSettings'
import { useOrgStore } from '@/stores/orgStore'
import { useAuthStore } from '@/stores/authStore'
import { getApiError } from '@/utils/format'

interface Entry {
  id: string
  timestamp: string
  action: string
  resourceId: string
  resourceType: string
  userId: string | null
}

export function SettingsPage() {
  const { timezone, setTimezone, name } = useOrgStore()
  const [zone, setZone] = useState<string>()
  const admin = useAuthStore((state) => state.user?.role === 'OrganizationAdmin')
  const save = useMutation({
    mutationFn: () => orgSettingsApi.patch(zone?.trim() || timezone),
    onSuccess: (r) => setTimezone(r.data.timezone),
  })
  return (
    <AppLayout>
      <div className="page-container">
        <PageHeader title="Workspace settings" subtitle={name} />
        <div className="settings-grid">
          <div className="stack">
            <form
              className="surface stack"
              onSubmit={(e) => {
                e.preventDefault()
                save.mutate()
              }}
            >
              <h2>Regional settings</h2>
              <Input
                label="Workspace timezone"
                list="zones"
                required
                value={zone ?? timezone}
                onChange={(e) => {
                  setZone(e.target.value)
                  save.reset()
                }}
              />
              <datalist id="zones">
                {['UTC', ...Intl.supportedValuesOf('timeZone')].map((z) => (
                  <option key={z} value={z} />
                ))}
              </datalist>
              <p className="hint">Used for ticket details and SLA deadlines.</p>
              <Button loading={save.isPending}>Save timezone</Button>
              {save.isError && <p role="alert">{getApiError(save.error)}</p>}
              {save.isSuccess && <p role="status">Timezone updated.</p>}
            </form>
            {admin && <Retention />}
          </div>
          {admin && <Audit />}
        </div>
      </div>
    </AppLayout>
  )
}

function Audit() {
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const log = useQuery({
    queryKey: ['audit', q, page],
    queryFn: () => apiClient.get<Entry[]>('/organization/audit', { params: { q, page } }),
  })
  return (
    <section className="surface stack">
      <h2>Audit log</h2>
      <Input
        type="search"
        aria-label="Search audit log"
        placeholder="Search action, resource or ID"
        value={q}
        onChange={(e) => {
          setPage(1)
          setQ(e.target.value)
        }}
      />
      {log.isLoading && <p>Loading history…</p>}
      {log.isError && <p role="alert">Could not load history.</p>}
      {log.data?.data.length === 0 && <p>No matching events.</p>}
      {log.data?.data.slice(0, 25).map((row) => (
        <div className="audit-row" key={row.id}>
          <strong>{row.action.replace(/([a-z])([A-Z])/g, '$1 $2')}</strong>
          <time>{new Date(row.timestamp).toLocaleString()}</time>
          <small>
            {row.resourceType} · {row.resourceId}
          </small>
          {row.userId && <small>Actor · {row.userId}</small>}
        </div>
      ))}
      <div className="queue-foot">
        <Button variant="secondary" disabled={page === 1} onClick={() => setPage(page - 1)}>
          Previous
        </Button>
        {page}
        <Button
          variant="secondary"
          disabled={(log.data?.data.length ?? 0) <= 25}
          onClick={() => setPage(page + 1)}
        >
          Next
        </Button>
      </div>
    </section>
  )
}

function Retention() {
  const [days, setDays] = useState<string>()
  const policy = useQuery({
    queryKey: ['retention'],
    queryFn: () =>
      apiClient.get<{
        days: number
        count: number
        oldest: { ticketNumber: number; id: string; updatedAt: string }[]
      }>('/organization/retention'),
  })
  const save = useMutation({
    mutationFn: () => apiClient.put('/organization/retention', { days: Number(days) }),
    onSuccess: () => {
      void policy.refetch()
    },
  })
  const data = policy.data?.data
  return (
    <form
      className="surface stack"
      onSubmit={(e) => {
        e.preventDefault()
        save.mutate()
      }}
    >
      <h2>Retention review</h2>
      {data && (
        <>
          <Input
            type="number"
            min={1}
            max={3650}
            required
            label="Days since last update"
            value={days ?? data.days}
            onChange={(e) => {
              save.reset()
              setDays(e.target.value)
            }}
          />
          <p className="hint">
            {data.count} closed tickets due for review after {data.days} days. Review is manual. No data is
            deleted automatically.
          </p>
          <Button variant="secondary" loading={save.isPending}>
            Save review schedule
          </Button>
          {data.count > 0 && (
            <details>
              <summary>Oldest tickets (up to 100)</summary>
              {data.oldest.map((t) => (
                <p key={t.id}>
                  <a href={'/tickets/' + t.id}>
                    #{t.ticketNumber} · {new Date(t.updatedAt).toLocaleDateString()}
                  </a>
                </p>
              ))}
            </details>
          )}
        </>
      )}
      {save.isSuccess && <p role="status">Schedule saved.</p>}
      {(save.isError || policy.isError) && <p role="alert">Could not access retention settings.</p>}
    </form>
  )
}
