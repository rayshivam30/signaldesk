import { useQuery } from '@tanstack/react-query'
import { analyticsApi } from '@/api/analytics'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { ErrorState, EmptyState } from '@/components/ui/EmptyState'
import { PageSpinner } from '@/components/ui/Spinner'
import { formatDate } from '@/utils/format'

function isoDate(date: Date) { return date.toISOString().slice(0, 10) }

export function AnalyticsPage() {
  const to = new Date()
  const from = new Date(to)
  from.setDate(from.getDate() - 29)
  const query = useQuery({
    queryKey: ['analytics', isoDate(from), isoDate(to)],
    queryFn: () => analyticsApi.overview(isoDate(from), isoDate(to)),
  })
  const report = query.data?.data
  const maxDaily = Math.max(1, ...(report?.dailyVolume.map(item => item.count) ?? []))

  return (
    <AppLayout>
      <div className="sd-style-2fb15b9f">
        <PageHeader title="Analytics" subtitle="Ticket volume, SLA performance, and current agent workload over the last 30 days." />
        {query.isLoading && <PageSpinner />}
        {query.isError && <ErrorState message="Analytics could not be loaded." onRetry={() => { void query.refetch() }} />}
        {report && report.totalTickets === 0 && <EmptyState icon="📊" title="No tickets in this period" description="Ticket metrics will appear after your team handles its first tickets." />}
        {report && report.totalTickets > 0 && (
          <>
            <section aria-label="Key metrics" className="analytics-metrics">
              <Metric label="Tickets created" value={String(report.totalTickets)} />
              <Metric label="SLA hit rate" value={report.slaHitRate === null ? '—' : `${Math.round(report.slaHitRate * 100)}%`} detail={`${report.resolvedWithSlaCount} resolved tickets with an SLA deadline`} />
              <Metric label="First response" value={report.averageFirstResponseMinutes === null ? '—' : `${Math.round(report.averageFirstResponseMinutes)} min`} detail="Average time to first agent reply" />
            </section>
            <div className="analytics-grid">
              <section className="analytics-card" aria-labelledby="daily-volume-heading">
                <h2 id="daily-volume-heading">Daily ticket volume</h2>
                <div className="analytics-bars" role="img" aria-label={`Daily ticket volume for ${report.totalTickets} tickets`}>
                  {report.dailyVolume.map(day => (
                    <div className="analytics-bar-column" key={day.date} title={`${formatDate(day.date)}: ${day.count} tickets`}>
                      <span className="analytics-bar-value">{day.count}</span>
                      <div className={`analytics-bar analytics-bar-height-${Math.ceil(day.count / maxDaily * 20)}`} />
                      <span className="analytics-bar-date">{new Date(`${day.date}T00:00:00`).toLocaleDateString(undefined, { day: 'numeric', month: 'short' })}</span>
                    </div>
                  ))}
                </div>
              </section>
              <section className="analytics-card" aria-labelledby="status-heading">
                <h2 id="status-heading">Tickets by status</h2>
                <ul className="analytics-list">
                  {report.byStatus.map(item => <li key={item.status}><span>{item.status}</span><strong>{item.count}</strong></li>)}
                </ul>
              </section>
              <section className="analytics-card" aria-labelledby="agent-load-heading">
                <h2 id="agent-load-heading">Agent workload</h2>
                {report.agentLoad.length === 0
                  ? <p className="analytics-muted">No assigned tickets in this period.</p>
                  : <ol className="analytics-list">{report.agentLoad.map(agent => <li key={agent.agentId}><span>{agent.agentName}</span><strong>{agent.count}</strong></li>)}</ol>}
              </section>
            </div>
          </>
        )}
      </div>
    </AppLayout>
  )
}

function Metric({ label, value, detail }: { label: string; value: string; detail?: string }) {
  return <article className="analytics-metric"><p>{label}</p><strong>{value}</strong>{detail && <span>{detail}</span>}</article>
}
