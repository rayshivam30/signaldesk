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

  return (
    <div className="ai-panel">
      <button
        onClick={() => setExpanded(e => !e)}
        aria-expanded={expanded}
        aria-controls={`ai-content-${ticketId}`}
        className="ai-panel-toggle">
        <span className="ai-panel-label">🤖 AI Analysis</span>
        <span className={`ai-chevron${expanded ? ' expanded' : ''}`}>▼</span>
      </button>

      {expanded && (
        <div id={`ai-content-${ticketId}`} className="ai-panel-body">
          {isLoading && (
            <p className="ai-placeholder">Loading AI analysis…</p>
          )}

          {!isLoading && runs.length === 0 && (
            <p className="ai-placeholder">
              No AI analysis yet. Analysis runs asynchronously after ticket creation.
            </p>
          )}

          {!isLoading && latest && (
            <>
              <div className="ai-status-row">
                <span
                  data-ai-status={latest.status === 'Completed' ? 'completed' : 'failed'}
                  className="ai-status">
                  {latest.status}
                </span>
                <span className="ai-model-meta">
                  {latest.modelName} · {latest.latencyMs}ms · {latest.tokenUsageTotal} tokens
                </span>
              </div>

              {parsed.detectedCategory && (
                <AiField label="Category" value={parsed.detectedCategory} />
              )}

              {parsed.detectedSentiment && (
                <div className="ai-field">
                  <p className="ai-field-label">Sentiment</p>
                  <span
                    data-sentiment={parsed.detectedSentiment}
                    className="ai-field-value sentiment-label">
                    {parsed.detectedSentiment}
                  </span>
                </div>
              )}

              {parsed.urgencyScore !== undefined && (
                <div className="ai-field">
                  <p className="ai-field-label">
                    Urgency Score — {Math.round(parsed.urgencyScore * 100)}%
                  </p>
                  <div className="ai-progress-track">
                    <progress
                      aria-label="AI urgency score"
                      max={100}
                      value={Math.round(parsed.urgencyScore * 100)}
                      data-urgency={parsed.urgencyScore > 0.7 ? 'high' : parsed.urgencyScore > 0.4 ? 'medium' : 'low'}
                      className="urgency-progress"
                    />
                  </div>
                </div>
              )}

              {parsed.keySummaryPoints && parsed.keySummaryPoints.length > 0 && (
                <div className="ai-field">
                  <p className="ai-field-label">Key Points</p>
                  <ul className="ai-key-points">
                    {parsed.keySummaryPoints.map((pt, i) => (
                      <li key={i} className="ai-key-point">{pt}</li>
                    ))}
                  </ul>
                </div>
              )}

              {parsed.suggestedResponseDraft && (
                <div className="ai-field">
                  <p className="ai-field-label">
                    Suggested Draft{' '}
                    <span className="ai-draft-warning">(review before sending)</span>
                  </p>
                  <div className="ai-draft-body">{parsed.suggestedResponseDraft}</div>
                  <p className="ai-draft-disclaimer">
                    ⚠️ Human review required before sending to customer.
                  </p>
                </div>
              )}

              {parsed.knowledgeSources && parsed.knowledgeSources.length > 0 && (
                <div className="ai-field">
                  <p className="ai-field-label">Knowledge sources</p>
                  <div className="ai-sources">
                    {parsed.knowledgeSources.map(source => (
                      <Link
                        key={`${source.id}-${source.version}`}
                        to={`/knowledge/${source.id}`}
                        className="ai-source-link">
                        {source.title}
                        <span className="ai-source-version"> · v{source.version}</span>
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
    <div className="ai-field">
      <p className="ai-field-label">{label}</p>
      <p className="ai-field-value">{value}</p>
    </div>
  )
}
