import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { ticketsApi } from '@/api/tickets'
import type { AiParsedOutput } from '@/types'

interface AiPanelProps {
  ticketId: string
}

export function AiPanel({ ticketId }: AiPanelProps) {
  const [expanded, setExpanded] = useState(true)

  const { data, isLoading } = useQuery({
    queryKey: ['ticket-ai-runs', ticketId],
    queryFn: () => ticketsApi.getAiRuns(ticketId),
    enabled: !!ticketId,
  })

  const runs = data?.data.data ?? []
  const latest = runs[0]

  let parsed: AiParsedOutput = {}
  if (latest?.parsedOutputJson) {
    try { parsed = JSON.parse(latest.parsedOutputJson) as AiParsedOutput } catch { /* empty */ }
  }

  const sentimentColor = {
    Positive: 'var(--status-resolved-color)',
    Neutral:  'var(--text-muted)',
    Negative: 'var(--status-escalated-color)',
    Frustrated: '#f87171',
    Urgent: 'var(--status-escalated-color)',
  }[parsed.detectedSentiment ?? ''] ?? 'var(--text-secondary)'

  return (
    <div style={{
      background: 'linear-gradient(135deg, rgba(124,58,237,0.06) 0%, rgba(34,211,238,0.04) 100%)',
      border: '1px solid rgba(124,58,237,0.2)',
      borderRadius: 'var(--radius-md)',
      overflow: 'hidden',
    }}>
      {/* Header */}
      <button
        onClick={() => setExpanded(e => !e)}
        style={{
          width: '100%',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          padding: '10px 13px',
          background: 'none',
          border: 'none',
          cursor: 'pointer',
          color: 'var(--text-primary)',
        }}
      >
        <span style={{ fontSize: '0.72rem', fontWeight: 700, letterSpacing: '0.08em', textTransform: 'uppercase', color: 'var(--accent)' }}>
          🤖 AI Analysis
        </span>
        <span style={{ fontSize: '0.8rem', color: 'var(--text-muted)', transform: expanded ? 'rotate(180deg)' : 'none', transition: 'transform var(--t-fast)' }}>▼</span>
      </button>

      {expanded && (
        <div style={{ padding: '0 13px 13px', display: 'flex', flexDirection: 'column', gap: '10px', animation: 'fadeIn 0.2s ease both' }}>
          {isLoading && (
            <p style={{ fontSize: '0.8rem', color: 'var(--text-muted)', fontStyle: 'italic' }}>Loading AI analysis…</p>
          )}

          {!isLoading && runs.length === 0 && (
            <p style={{ fontSize: '0.78rem', color: 'var(--text-muted)', fontStyle: 'italic' }}>
              No AI analysis yet. Analysis runs asynchronously after ticket creation.
            </p>
          )}

          {!isLoading && latest && (
            <>
              {/* Status pill */}
              <div style={{ display: 'flex', alignItems: 'center', gap: '6px', flexWrap: 'wrap' }}>
                <span style={{
                  fontSize: '0.68rem', fontWeight: 700, padding: '2px 8px',
                  borderRadius: 'var(--radius-full)',
                  background: latest.status === 'Completed' ? 'rgba(52,211,153,0.1)' : 'rgba(248,113,113,0.1)',
                  border: `1px solid ${latest.status === 'Completed' ? 'rgba(52,211,153,0.3)' : 'rgba(248,113,113,0.3)'}`,
                  color: latest.status === 'Completed' ? '#34d399' : '#f87171',
                }}>
                  {latest.status}
                </span>
                <span style={{ fontSize: '0.68rem', color: 'var(--text-muted)' }}>{latest.modelName} · {latest.latencyMs}ms · {latest.tokenUsageTotal} tokens</span>
              </div>

              {/* Category */}
              {parsed.detectedCategory && (
                <AiField label="Category" value={parsed.detectedCategory} />
              )}

              {/* Sentiment */}
              {parsed.detectedSentiment && (
                <div>
                  <p style={{ fontSize: '0.68rem', fontWeight: 600, color: 'var(--text-muted)', marginBottom: '3px' }}>Sentiment</p>
                  <span style={{ fontSize: '0.8rem', fontWeight: 700, color: sentimentColor }}>{parsed.detectedSentiment}</span>
                </div>
              )}

              {/* Urgency */}
              {parsed.urgencyScore !== undefined && (
                <div>
                  <p style={{ fontSize: '0.68rem', fontWeight: 600, color: 'var(--text-muted)', marginBottom: '4px' }}>
                    Urgency Score — {Math.round(parsed.urgencyScore * 100)}%
                  </p>
                  <div style={{ height: 4, borderRadius: 'var(--radius-full)', background: 'rgba(255,255,255,0.08)' }}>
                    <div style={{
                      height: '100%', borderRadius: 'var(--radius-full)',
                      width: `${Math.round(parsed.urgencyScore * 100)}%`,
                      background: parsed.urgencyScore > 0.7
                        ? 'var(--status-escalated-color)'
                        : parsed.urgencyScore > 0.4
                          ? 'var(--status-waiting-color)'
                          : 'var(--status-resolved-color)',
                      transition: 'width 0.5s ease',
                    }} />
                  </div>
                </div>
              )}

              {/* Key points */}
              {parsed.keySummaryPoints && parsed.keySummaryPoints.length > 0 && (
                <div>
                  <p style={{ fontSize: '0.68rem', fontWeight: 600, color: 'var(--text-muted)', marginBottom: '5px' }}>Key Points</p>
                  <ul style={{ paddingLeft: '1rem', margin: 0, display: 'flex', flexDirection: 'column', gap: '3px' }}>
                    {parsed.keySummaryPoints.map((pt, i) => (
                      <li key={i} style={{ fontSize: '0.78rem', color: 'var(--text-secondary)', lineHeight: 1.5 }}>{pt}</li>
                    ))}
                  </ul>
                </div>
              )}

              {/* Suggested draft */}
              {parsed.suggestedResponseDraft && (
                <div>
                  <p style={{ fontSize: '0.68rem', fontWeight: 600, color: 'var(--text-muted)', marginBottom: '5px' }}>
                    Suggested Draft <span style={{ color: 'var(--status-waiting-color)', fontWeight: 400 }}>(review before sending)</span>
                  </p>
                  <div style={{
                    padding: '10px 12px',
                    borderRadius: 'var(--radius-sm)',
                    background: 'rgba(255,255,255,0.03)',
                    border: '1px solid var(--border-subtle)',
                    fontSize: '0.78rem',
                    color: 'var(--text-secondary)',
                    lineHeight: 1.65,
                    whiteSpace: 'pre-wrap',
                    maxHeight: 160,
                    overflowY: 'auto',
                  }}>
                    {parsed.suggestedResponseDraft}
                  </div>
                  <p style={{ fontSize: '0.66rem', color: 'var(--text-muted)', marginTop: '4px', fontStyle: 'italic' }}>
                    ⚠️ Human review required before sending to customer.
                  </p>
                </div>
              )}

              {parsed.knowledgeSources && parsed.knowledgeSources.length > 0 && (
                <div>
                  <p style={{ fontSize: '0.68rem', fontWeight: 600, color: 'var(--text-muted)', marginBottom: '5px' }}>Knowledge sources</p>
                  <div style={{ display: 'flex', flexDirection: 'column', gap: '4px' }}>
                    {parsed.knowledgeSources.map(source => (
                      <Link key={`${source.id}-${source.version}`} to={`/knowledge/${source.id}`} style={{ fontSize: '0.76rem', color: 'var(--text-link)' }}>
                        {source.title} <span style={{ color: 'var(--text-muted)' }}>· v{source.version}</span>
                      </Link>
                    ))}
                  </div>
                </div>
              )}
            </>
          )}
        </div>
      )}
    </div>
  )
}

function AiField({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <p style={{ fontSize: '0.68rem', fontWeight: 600, color: 'var(--text-muted)', marginBottom: '2px' }}>{label}</p>
      <p style={{ fontSize: '0.8rem', color: 'var(--text-secondary)' }}>{value}</p>
    </div>
  )
}
