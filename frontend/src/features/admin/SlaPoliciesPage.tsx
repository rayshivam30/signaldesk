import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { slaApi } from '@/api/sla'
import type { SlaPolicyDto } from '@/types'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { Button } from '@/components/ui/Button'
import { Input } from '@/components/ui/Input'
import { Modal } from '@/components/ui/Modal'
import { PageSpinner } from '@/components/ui/Spinner'
import { EmptyState, ErrorState } from '@/components/ui/EmptyState'
import { getApiError } from '@/utils/format'
import { useAuthStore } from '@/stores/authStore'

export function SlaPoliciesPage() {
  const queryClient = useQueryClient()
  const canEdit = useAuthStore(state => state.user?.role === 'OrganizationAdmin')
  const [editing, setEditing] = useState<SlaPolicyDto | null>(null)
  const policiesQuery = useQuery({ queryKey: ['sla-policies'], queryFn: slaApi.listPolicies })
  const save = useMutation({
    mutationFn: slaApi.updatePolicy,
    onSuccess: async () => {
      setEditing(null)
      await queryClient.invalidateQueries({ queryKey: ['sla-policies'] })
    },
  })
  const policies = policiesQuery.data?.data.data ?? []

  return (
    <AppLayout>
      <div style={{ padding: '2rem', maxWidth: 1050, margin: '0 auto', width: '100%' }}>
        <PageHeader title="SLA policies" subtitle="Response and resolution targets by customer tier and ticket priority." />
        {policiesQuery.isLoading && <PageSpinner />}
        {policiesQuery.isError && <ErrorState message="SLA policies could not be loaded." onRetry={() => { void policiesQuery.refetch() }} />}
        {!policiesQuery.isLoading && !policiesQuery.isError && policies.length === 0 && (
          <EmptyState icon="⏱️" title="No SLA targets configured" description="Default targets will be used until policies are available." />
        )}
        {!policiesQuery.isLoading && !policiesQuery.isError && policies.length > 0 && (
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(min(100%, 280px), 1fr))', gap: '0.75rem' }}>
            {policies.map(policy => (
              <article key={`${policy.customerTier}:${policy.priority}`} style={{ padding: '1rem', borderRadius: 'var(--radius-md)', background: 'var(--bg-card)', border: '1px solid var(--border-subtle)' }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', gap: '0.5rem', marginBottom: '0.75rem' }}>
                  <strong>{policy.customerTier}</strong><span style={{ color: 'var(--accent)' }}>{policy.priority}</span>
                </div>
                <div style={{ color: 'var(--text-secondary)', fontSize: '0.82rem', lineHeight: 1.8 }}>
                  <div>First response: {formatDuration(policy.firstResponseMinutes)}</div>
                  <div>Resolution: {formatDuration(policy.resolutionMinutes)}</div>
                </div>
                {canEdit && <Button size="sm" variant="secondary" style={{ marginTop: '0.75rem' }} onClick={() => { save.reset(); setEditing(policy) }}>Edit targets</Button>}
              </article>
            ))}
          </div>
        )}
      </div>
      <Modal open={Boolean(editing)} onClose={() => setEditing(null)} title={`Edit ${editing?.customerTier ?? ''} ${editing?.priority ?? ''} targets`}>
        {editing && <SlaPolicyForm key={`${editing.customerTier}:${editing.priority}`} policy={editing}
          saving={save.isPending} error={save.error ? getApiError(save.error) : ''}
          onCancel={() => setEditing(null)} onSave={policy => save.mutate(policy)} />}
      </Modal>
    </AppLayout>
  )
}

function SlaPolicyForm({ policy, saving, error, onCancel, onSave }: {
  policy: SlaPolicyDto
  saving: boolean
  error: string
  onCancel: () => void
  onSave: (policy: SlaPolicyDto) => void
}) {
  const [firstResponse, setFirstResponse] = useState(String(policy.firstResponseMinutes))
  const [resolution, setResolution] = useState(String(policy.resolutionMinutes))
  return (
    <form onSubmit={event => {
      event.preventDefault()
      onSave({ ...policy, firstResponseMinutes: Number(firstResponse), resolutionMinutes: Number(resolution) })
    }} style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
      {error && <p role="alert" style={{ color: '#f87171', fontSize: '0.82rem' }}>{error}</p>}
      <Input label="First response (minutes)" type="number" min={1} max={43200} required value={firstResponse} onChange={event => setFirstResponse(event.target.value)} />
      <Input label="Resolution (minutes)" type="number" min={1} max={129600} required value={resolution} onChange={event => setResolution(event.target.value)} />
      <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem' }}>
        <Button type="button" variant="secondary" onClick={onCancel}>Cancel</Button>
        <Button type="submit" loading={saving}>Save targets</Button>
      </div>
    </form>
  )
}

function formatDuration(minutes: number) {
  if (minutes < 60) return `${minutes} min`
  const hours = minutes / 60
  if (hours < 24) return `${Number.isInteger(hours) ? hours : hours.toFixed(1)} hr`
  const days = hours / 24
  return `${Number.isInteger(days) ? days : days.toFixed(1)} days`
}
