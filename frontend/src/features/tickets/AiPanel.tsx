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
    <div className="sd-style-6f561527">
      {/* Header */}
      <button
        onClick={() => setExpanded(e => !e)}
        aria-expanded={expanded}
        aria-controls={`ai-content-${ticketId}`}
       className="sd-style-bc083378">
        <span className="sd-style-45f83633">
          🤖 AI Analysis
        </span>
        <span className={`sd-style-bf316190 ai-chevron${expanded ? ' expanded' : ''}`}>▼</span>
      </button>

      {expanded && (
        <div id={`ai-content-${ticketId}`} className="sd-style-12dc420a">
          {isLoading && (
            <p className="sd-style-d5e19ef3">Loading AI analysis…</p>
          )}

          {!isLoading && runs.length === 0 && (
            <p className="sd-style-3e117f83">
              No AI analysis yet. Analysis runs asynchronously after ticket creation.
            </p>
          )}

          {!isLoading && latest && (
            <>
              {/* Status pill */}
              <div className="sd-style-b3e343ff">
                <span data-ai-status={latest.status === 'Completed' ? 'completed' : 'failed'} className="sd-style-216b314f ai-status">
                  {latest.status}
                </span>
                <span className="sd-style-78985aba">{latest.modelName} · {latest.latencyMs}ms · {latest.tokenUsageTotal} tokens</span>
              </div>

              {/* Category */}
              {parsed.detectedCategory && (
                <AiField label="Category" value={parsed.detectedCategory} />
              )}

              {/* Sentiment */}
              {parsed.detectedSentiment && (
                <div>
                  <p className="sd-style-4a680420">Sentiment</p>
                  <span data-sentiment={parsed.detectedSentiment} className="sd-style-4de8339b sentiment-label">{parsed.detectedSentiment}</span>
                </div>
              )}

              {/* Urgency */}
              {parsed.urgencyScore !== undefined && (
                <div>
                  <p className="sd-style-ae78c966">
                    Urgency Score — {Math.round(parsed.urgencyScore * 100)}%
                  </p>
                  <div className="sd-style-402e3d0c">
                    <progress aria-label="AI urgency score" max={100} value={Math.round(parsed.urgencyScore * 100)}
                      data-urgency={parsed.urgencyScore > 0.7 ? 'high' : parsed.urgencyScore > 0.4 ? 'medium' : 'low'}
                      className="sd-style-6390c1a1 urgency-progress" />
                  </div>
                </div>
              )}

              {/* Key points */}
              {parsed.keySummaryPoints && parsed.keySummaryPoints.length > 0 && (
                <div>
                  <p className="sd-style-5717d0d9">Key Points</p>
                  <ul className="sd-style-0c16bd0f">
                    {parsed.keySummaryPoints.map((pt, i) => (
                      <li key={i} className="sd-style-2936c520">{pt}</li>
                    ))}
                  </ul>
                </div>
              )}

              {/* Suggested draft */}
              {parsed.suggestedResponseDraft && (
                <div>
                  <p className="sd-style-5717d0d9">
                    Suggested Draft <span className="sd-style-300d1084">(review before sending)</span>
                  </p>
                  <div className="sd-style-e62e349b">
                    {parsed.suggestedResponseDraft}
                  </div>
                  <p className="sd-style-abde113b">
                    ⚠️ Human review required before sending to customer.
                  </p>
                </div>
              )}

              {parsed.knowledgeSources && parsed.knowledgeSources.length > 0 && (
                <div>
                  <p className="sd-style-5717d0d9">Knowledge sources</p>
                  <div className="sd-style-28e216c7">
                    {parsed.knowledgeSources.map(source => (
                      <Link key={`${source.id}-${source.version}`} to={`/knowledge/${source.id}`} className="sd-style-78aa6c26">
                        {source.title} <span className="sd-style-5872de20">· v{source.version}</span>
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
      <p className="sd-style-5dbfd33f">{label}</p>
      <p className="sd-style-af351cf1">{value}</p>
    </div>
  )
}
