import { useState } from 'react'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { outboxApi, type FailedOutboxMessage } from '@/api/outbox'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { Button } from '@/components/ui/Button'
import { Modal } from '@/components/ui/Modal'
import { EmptyState, ErrorState } from '@/components/ui/EmptyState'
import { PageSpinner } from '@/components/ui/Spinner'
import { formatDate, getApiError } from '@/utils/format'

export function OutboxPage() {
  const queryClient = useQueryClient()
  const [selected, setSelected] = useState<FailedOutboxMessage | null>(null)
  const [replayError, setReplayError] = useState<string | null>(null)

  const query = useQuery({
    queryKey: ['admin-outbox-failed'],
    queryFn: () => outboxApi.getFailed(),
    refetchInterval: 10_000,
  })

  const replayMutation = useMutation({
    mutationFn: (msg: FailedOutboxMessage) =>
      outboxApi.replay(msg.id, {
        expectedEventType: msg.eventType,
        expectedCorrelationId: msg.correlationId,
      }),
    onSuccess: () => {
      setSelected(null)
      setReplayError(null)
      void queryClient.invalidateQueries({ queryKey: ['admin-outbox-failed'] })
    },
    onError: (err) => {
      setReplayError(getApiError(err))
    },
  })

  const messages = query.data?.data ?? []

  return (
    <AppLayout>
      <div className="page-container">
        <PageHeader
          title="Outbox Operations"
          subtitle="Review failed deliveries before retrying them."
          action={
            <Button
              variant="secondary"
              size="sm"
              loading={query.isFetching}
              onClick={() => {
                void query.refetch()
              }}
            >
              Refresh
            </Button>
          }
        />

        {query.isLoading && <PageSpinner />}
        {query.isError && (
          <ErrorState
            message="Unable to load failed outbox messages."
            onRetry={() => {
              void query.refetch()
            }}
          />
        )}

        {!query.isLoading && !query.isError && messages.length === 0 && (
          <EmptyState
            icon="✅"
            title="All outbox messages healthy"
            description="There are currently no failed outbox events in this organization."
          />
        )}

        {!query.isLoading && messages.length > 0 && (
          <div className="table-wrapper">
            <table className="data-table" aria-label="Failed outbox messages">
              <thead>
                <tr>
                  <th>Event Type</th>
                  <th>Aggregate</th>
                  <th>Correlation ID</th>
                  <th>Retries</th>
                  <th>Failed At</th>
                  <th>Action</th>
                </tr>
              </thead>
              <tbody>
                {messages.map((msg) => (
                  <tr key={msg.id}>
                    <td>
                      <span className="code-badge">{msg.eventType}</span>
                    </td>
                    <td>
                      {msg.aggregateType} ({msg.aggregateId.slice(0, 8)}…)
                    </td>
                    <td className="monospace-text">{msg.correlationId}</td>
                    <td>
                      <span className="badge-danger">{msg.retryCount} retries</span>
                    </td>
                    <td>{formatDate(msg.createdAt)}</td>
                    <td>
                      <Button
                        variant="outline"
                        size="sm"
                        onClick={() => {
                          setSelected(msg)
                          setReplayError(null)
                        }}
                      >
                        Review & Replay
                      </Button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        {selected && (
          <Modal open={true} onClose={() => setSelected(null)} title="Replay Failed Outbox Event">
            <div className="modal-body-stack">
              <p>
                Are you sure you want to replay this failed event? It will be re-queued with retry count reset
                to 0.
              </p>
              <div className="info-box">
                <div>
                  <strong>Event:</strong> {selected.eventType}
                </div>
                <div>
                  <strong>Aggregate:</strong> {selected.aggregateType} / {selected.aggregateId}
                </div>
                <div>
                  <strong>Correlation ID:</strong> {selected.correlationId}
                </div>
                <div>
                  <strong>Failed attempts:</strong> {selected.retryCount}
                </div>
              </div>

              {replayError && (
                <p className="form-error" role="alert">
                  {replayError}
                </p>
              )}

              <div className="modal-actions">
                <Button variant="ghost" onClick={() => setSelected(null)} disabled={replayMutation.isPending}>
                  Cancel
                </Button>
                <Button
                  variant="primary"
                  loading={replayMutation.isPending}
                  onClick={() => replayMutation.mutate(selected)}
                >
                  Replay Event
                </Button>
              </div>
            </div>
          </Modal>
        )}
      </div>
    </AppLayout>
  )
}
