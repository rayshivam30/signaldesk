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
  const unreadCount = notifications.filter(n => !n.readAt).length

  return (
    <AppLayout>
      <div className="page-container">
        <PageHeader title="Notifications" subtitle={`${unreadCount} unread`} />
        {query.isLoading && <PageSpinner />}
        {query.isError && <ErrorState message="Notifications could not be loaded." onRetry={() => { void query.refetch() }} />}

        {!query.isLoading && !query.isError && notifications.length === 0 && (
          <EmptyState icon="🔔" title="You're all caught up" description="SLA risk and breach alerts will appear here." />
        )}

        {!query.isLoading && !query.isError && notifications.length > 0 && (
          <div className="notifications-list">
            {notifications.map(notification => (
              <article key={notification.id} className={`notification-card${notification.readAt ? ' read' : ' unread'}`}>
                <Link to={`/tickets/${notification.ticketId}`} className="notification-link">
                  <div className="notification-title-row">
                    {!notification.readAt && <span aria-label="Unread" className="notification-dot" />}
                    <strong className="notification-title">{notification.title}</strong>
                    <span className="notification-ticket">Ticket #{notification.ticketId.slice(0, 8)}</span>
                  </div>
                  <p className="notification-message">{notification.message}</p>
                  <time className="notification-time">{formatDateTime(notification.createdAt)}</time>
                </Link>
                {!notification.readAt && (
                  <Button size="sm" variant="secondary"
                    loading={markRead.isPending && markRead.variables === notification.id}
                    onClick={() => markRead.mutate(notification.id)}>
                    Mark read
                  </Button>
                )}
              </article>
            ))}
          </div>
        )}
      </div>
    </AppLayout>
  )
}
