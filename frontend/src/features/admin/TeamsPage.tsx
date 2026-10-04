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
      <div className="sd-style-e78fdc50">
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
          <div className="sd-style-e807975d">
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
  return (
    <div
      className="sd-style-5c0814f2 hover-card">
      <div className="sd-style-e44b528f">
        <div className="sd-style-4d5db78e">
          🏷️
        </div>
        <div>
          <div className="sd-style-2cac2315">{team.name}</div>
          <div className="sd-style-6cfae27e">Created {formatDate(team.createdAt)}</div>
        </div>
      </div>
      {team.description && (
        <p className="sd-style-c525f6b9">{team.description}</p>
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
    <form onSubmit={(e) => { e.preventDefault(); create.mutate() }} className="sd-style-2c54f9d8">
      {error && <p className="sd-style-e29953df">{error}</p>}
      <Input id="team-name" label="Team Name" value={name} onChange={e => setName(e.target.value)}
        placeholder="e.g. Billing Support" required />
      <Input id="team-desc" label="Description" value={description} onChange={e => setDescription(e.target.value)}
        placeholder="What does this team handle?" />
      <Button id="team-submit" type="submit" loading={create.isPending} className="sd-style-0466783d">Create Team</Button>
    </form>
  )
}
