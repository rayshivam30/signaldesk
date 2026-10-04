import { useState } from 'react'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { teamsApi } from '@/api/teams'
import type { TeamDto } from '@/types'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { Button } from '@/components/ui/Button'
import { Input } from '@/components/ui/Input'
import { Modal } from '@/components/ui/Modal'
import { PageSpinner } from '@/components/ui/Spinner'
import { EmptyState, ErrorState } from '@/components/ui/EmptyState'
import { formatDate, getApiError } from '@/utils/format'
import { useAuthStore } from '@/stores/authStore'

export function TeamsPage() {
  const isAdmin = useAuthStore(state => state.user?.role === 'OrganizationAdmin')
  const qc = useQueryClient()
  const [createOpen, setCreateOpen] = useState(false)

  const { data, isLoading, isError, refetch } = useQuery({
    queryKey: ['teams'],
    queryFn: teamsApi.list,
  })

  const teams: TeamDto[] = data?.data?.data ?? []

  return (
    <AppLayout>
      <div style={{ padding: '2rem', maxWidth: 900, margin: '0 auto', width: '100%' }}>
        <PageHeader
          title="Support Teams"
          subtitle={`${teams.length} teams in your organization`}
          action={isAdmin ? (
            <Button id="create-team-btn" onClick={() => setCreateOpen(true)} icon={<span>＋</span>}>
              New Team
            </Button>
          ) : undefined}
        />

        {isLoading && <PageSpinner />}
        {isError && <ErrorState onRetry={refetch} />}

        {!isLoading && !isError && teams.length === 0 && (
          <EmptyState icon="🏷️" title="No teams yet"
            description="Create teams to route tickets to the right people."
            action={isAdmin ? <Button variant="secondary" size="sm" onClick={() => setCreateOpen(true)}>Create Team</Button> : undefined}
          />
        )}

        {!isLoading && !isError && teams.length > 0 && (
          <div style={{
            display: 'grid',
            gridTemplateColumns: 'repeat(auto-fill, minmax(280px, 1fr))',
            gap: '0.75rem',
          }}>
            {teams.map((team) => <TeamCard key={team.id} team={team} />)}
          </div>
        )}
      </div>

      {isAdmin && <Modal open={createOpen} onClose={() => setCreateOpen(false)} title="Create Team">
        <CreateTeamForm onSuccess={() => {
          setCreateOpen(false)
          void qc.invalidateQueries({ queryKey: ['teams'] })
        }} />
      </Modal>}
    </AppLayout>
  )
}

function TeamCard({ team }: { team: TeamDto }) {
  const [hovered, setHovered] = useState(false)

  return (
    <div
      onMouseEnter={() => setHovered(true)}
      onMouseLeave={() => setHovered(false)}
      style={{
        padding: '1.25rem',
        borderRadius: 'var(--radius-lg)',
        background: hovered ? 'var(--bg-card-hover)' : 'var(--bg-card)',
        border: `1px solid ${hovered ? 'var(--border-default)' : 'var(--border-subtle)'}`,
        transition: 'all var(--t-fast)',
        animation: 'fadeIn 0.2s ease both',
      }}
    >
      <div style={{ display: 'flex', alignItems: 'center', gap: '10px', marginBottom: '0.6rem' }}>
        <div style={{
          width: 36, height: 36, borderRadius: 'var(--radius-sm)',
          background: 'linear-gradient(135deg, var(--accent-light) 0%, var(--cyan-light) 100%)',
          border: '1px solid var(--border-subtle)',
          display: 'flex', alignItems: 'center', justifyContent: 'center',
          fontSize: '1rem', flexShrink: 0,
        }}>
          🏷️
        </div>
        <div>
          <div style={{ fontSize: '0.92rem', fontWeight: 700, color: 'var(--text-primary)' }}>{team.name}</div>
          <div style={{ fontSize: '0.72rem', color: 'var(--text-muted)' }}>Created {formatDate(team.createdAt)}</div>
        </div>
      </div>
      {team.description && (
        <p style={{ fontSize: '0.82rem', color: 'var(--text-secondary)', lineHeight: 1.6 }}>{team.description}</p>
      )}
    </div>
  )
}

function CreateTeamForm({ onSuccess }: { onSuccess: () => void }) {
  const [name, setName]           = useState('')
  const [description, setDescription] = useState('')
  const [error, setError]         = useState('')

  const create = useMutation({
    mutationFn: () => teamsApi.create({ name, description }),
    onSuccess,
    onError: (err) => setError(getApiError(err)),
  })

  return (
    <form onSubmit={(e) => { e.preventDefault(); create.mutate() }}
      style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      {error && <p style={{ color: '#f87171', fontSize: '0.84rem' }}>{error}</p>}
      <Input id="team-name" label="Team Name" value={name} onChange={e => setName(e.target.value)}
        placeholder="e.g. Billing Support" required />
      <Input id="team-desc" label="Description" value={description} onChange={e => setDescription(e.target.value)}
        placeholder="What does this team handle?" />
      <Button id="team-submit" type="submit" loading={create.isPending} style={{ width: '100%' }}>Create Team</Button>
    </form>
  )
}
