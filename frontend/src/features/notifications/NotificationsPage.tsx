import { Link } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { notificationsApi } from '@/api/notifications'
import { useTicketRealtime } from '@/hooks/useTicketRealtime'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { Button } from '@/components/ui/Button'
import { EmptyState, ErrorState } from '@/components/ui/EmptyState'
import { PageSpinner } from '@/components/ui/Spinner'
import { formatDateTime } from '@/utils/format'

export function NotificationsPage() {
  const queryClient = useQueryClient()
  useTicketRealtime()
  const query = useQuery({ queryKey: ['notifications'], queryFn: notificationsApi.list })
  const markRead = useMutation({
    mutationFn: notificationsApi.markRead,
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: ['notifications'] }) },
  })
  const notifications = query.data?.data.data ?? []
  const unreadCount = notifications.filter(notification => !notification.readAt).length

  return (
    <AppLayout>
      <div style={{ padding: '2rem', maxWidth: 900, margin: '0 auto', width: '100%' }}>
        <PageHeader title="Notifications" subtitle={`${unreadCount} unread`} />
        {query.isLoading && <PageSpinner />}
        {query.isError && <ErrorState message="Notifications could not be loaded." onRetry={() => { void query.refetch() }} />}
        {!query.isLoading && !query.isError && notifications.length === 0 && (
          <EmptyState icon="🔔" title="You're all caught up" description="SLA risk and breach alerts will appear here." />
        )}
        {!query.isLoading && !query.isError && notifications.length > 0 && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.6rem' }}>
            {notifications.map(notification => (
              <article key={notification.id} style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: '1rem', padding: '1rem', borderRadius: 'var(--radius-md)', background: notification.readAt ? 'var(--bg-card)' : 'var(--bg-card-hover)', border: '1px solid var(--border-subtle)' }}>
                <Link to={`/tickets/${notification.ticketId}`} style={{ color: 'inherit', textDecoration: 'none', minWidth: 0, flex: 1 }}>
                  <div style={{ display: 'flex', alignItems: 'center', gap: '0.55rem', marginBottom: '0.25rem' }}>
                    {!notification.readAt && <span aria-label="Unread" style={{ width: 7, height: 7, borderRadius: '50%', background: 'var(--cyan)' }} />}
                    <strong style={{ fontSize: '0.88rem' }}>{notification.title}</strong>
                    <span style={{ color: 'var(--text-muted)', fontSize: '0.72rem' }}>Ticket #{notification.ticketId.slice(0, 8)}</span>
                  </div>
                  <p style={{ color: 'var(--text-secondary)', fontSize: '0.8rem' }}>{notification.message}</p>
                  <time style={{ color: 'var(--text-muted)', fontSize: '0.7rem' }}>{formatDateTime(notification.createdAt)}</time>
                </Link>
                {!notification.readAt && <Button size="sm" variant="secondary" loading={markRead.isPending && markRead.variables === notification.id} onClick={() => markRead.mutate(notification.id)}>Mark read</Button>}
              </article>
            ))}
          </div>
        )}
      </div>
    </AppLayout>
  )
}
