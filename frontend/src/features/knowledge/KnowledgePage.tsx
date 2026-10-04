import { useState } from 'react'
import type { FormEvent } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { knowledgeApi } from '@/api/knowledge'
import type { ArticleStatus, KnowledgeArticleDto } from '@/types'
import { useAuthStore } from '@/stores/authStore'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { Button } from '@/components/ui/Button'
import { Input, Select, TextArea } from '@/components/ui/Input'
import { ConfirmModal, Modal } from '@/components/ui/Modal'
import { EmptyState, ErrorState } from '@/components/ui/EmptyState'
import { PageSpinner } from '@/components/ui/Spinner'
import { formatDate, getApiError } from '@/utils/format'

const statusColors: Record<ArticleStatus, { color: string; bg: string }> = {
  Draft: { color: '#fbbf24', bg: 'rgba(251,191,36,0.1)' },
  Published: { color: '#34d399', bg: 'rgba(52,211,153,0.1)' },
  Archived: { color: '#94a3b8', bg: 'rgba(148,163,184,0.1)' },
}

export function KnowledgePage() {
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const { articleId } = useParams()
  const user = useAuthStore(state => state.user)
  const canManage = user?.role === 'OrganizationAdmin' || user?.role === 'SupportManager'
  const [status, setStatus] = useState('')
  const [searchInput, setSearchInput] = useState('')
  const [semanticQuery, setSemanticQuery] = useState('')
  const [page, setPage] = useState(1)
  const [editorOpen, setEditorOpen] = useState(false)
  const [editing, setEditing] = useState<KnowledgeArticleDto | null>(null)
  const [viewing, setViewing] = useState<KnowledgeArticleDto | null>(null)
  const [archiving, setArchiving] = useState<KnowledgeArticleDto | null>(null)
  const [actionError, setActionError] = useState('')

  const listQuery = useQuery({
    queryKey: ['knowledge', 'list', page, status],
    queryFn: () => knowledgeApi.list({ page, pageSize: 12, status: status || undefined }),
    enabled: !semanticQuery,
  })
  const searchQuery = useQuery({
    queryKey: ['knowledge', 'semantic-search', semanticQuery],
    queryFn: () => knowledgeApi.search(semanticQuery, 20),
    enabled: Boolean(semanticQuery),
  })
  const articleQuery = useQuery({
    queryKey: ['knowledge', 'article', articleId],
    queryFn: () => knowledgeApi.getById(articleId!),
    enabled: Boolean(articleId),
  })
  const linkedArticle = articleQuery.data?.data?.data
  const activeArticle = viewing ?? (articleId ? linkedArticle ?? null : null)

  const articles = semanticQuery
    ? searchQuery.data?.data?.data ?? []
    : listQuery.data?.data?.data ?? []
  const pagination = listQuery.data?.data?.pagination
  const loading = semanticQuery ? searchQuery.isLoading : listQuery.isLoading
  const isError = semanticQuery ? searchQuery.isError : listQuery.isError
  const refetch = semanticQuery ? searchQuery.refetch : listQuery.refetch


  const publish = useMutation({
    mutationFn: knowledgeApi.publish,
    onSuccess: async () => { setActionError(''); await queryClient.invalidateQueries({ queryKey: ['knowledge'] }) },
    onError: error => setActionError(getApiError(error)),
  })
  const archive = useMutation({
    mutationFn: (id: string) => knowledgeApi.archive(id),
    onSuccess: async () => { setArchiving(null); setActionError(''); await queryClient.invalidateQueries({ queryKey: ['knowledge'] }) },
    onError: error => setActionError(getApiError(error)),
  })

  function applySearch(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setPage(1)
    setSemanticQuery(searchInput.trim())
  }

  function clearSearch() {
    setSearchInput('')
    setSemanticQuery('')
  }

  function openEditor(article: KnowledgeArticleDto | null = null) {
    setEditing(article)
    setEditorOpen(true)
  }

  return (
    <AppLayout>
      <div style={{ padding: '2rem', maxWidth: 1180, margin: '0 auto', width: '100%' }}>
        <PageHeader
          title="Knowledge base"
          subtitle="Search approved guidance and manage your team's support articles."
          action={canManage ? <Button onClick={() => openEditor()} icon={<span>＋</span>}>New article</Button> : undefined}
        />

        <form onSubmit={applySearch} style={{ display: 'flex', gap: '0.65rem', marginBottom: '1rem' }}>
          <Input
            aria-label="Search knowledge articles"
            placeholder="Search published guidance…"
            value={searchInput}
            onChange={event => setSearchInput(event.target.value)}
            style={{ minWidth: 0 }}
          />
          <Button type="submit" variant="secondary" disabled={!searchInput.trim()}>Search</Button>
          {semanticQuery && <Button type="button" variant="ghost" onClick={clearSearch}>Clear</Button>}
        </form>

        {!semanticQuery && (
          <div style={{ maxWidth: 260, marginBottom: '1.25rem' }}>
            <Select label="Status" value={status} onChange={value => { setStatus(value); setPage(1) }} placeholder="All statuses"
              options={[{ value: 'Draft', label: 'Draft' }, { value: 'Published', label: 'Published' }, { value: 'Archived', label: 'Archived' }]} />
          </div>
        )}

        {actionError && <div role="alert" style={{ marginBottom: '1rem', color: '#f87171', fontSize: '0.86rem' }}>{actionError}</div>}
        {loading && <PageSpinner />}
        {isError && <ErrorState message="Knowledge articles could not be loaded." onRetry={() => { void refetch() }} />}
        {articleId && articleQuery.isLoading && <PageSpinner />}
        {articleId && articleQuery.isError && (
          <ErrorState message="This knowledge article could not be loaded." onRetry={() => { void articleQuery.refetch() }} />
        )}

        {!loading && !isError && articles.length === 0 && (
          <EmptyState
            icon="📚"
            title={semanticQuery ? 'No matching published articles' : 'No articles found'}
            description={semanticQuery ? 'Try different words or clear the search to browse the knowledge base.' : 'Create a draft article to start building your support knowledge base.'}
            action={canManage && !semanticQuery ? <Button variant="secondary" size="sm" onClick={() => openEditor()}>Create an article</Button> : undefined}
          />
        )}

        {!loading && !isError && articles.length > 0 && (
          <>
            {semanticQuery && <p style={{ color: 'var(--text-muted)', fontSize: '0.78rem', marginBottom: '0.8rem' }}>Semantic results for “{semanticQuery}”</p>}
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(min(100%, 320px), 1fr))', gap: '0.8rem' }}>
              {articles.map(article => (
                <ArticleCard
                  key={article.id}
                  article={article}
                  canManage={canManage}
                  onView={() => setViewing(article)}
                  onEdit={() => openEditor(article)}
                  onPublish={() => { setActionError(''); publish.mutate(article.id) }}
                  onArchive={() => setArchiving(article)}
                  publishing={publish.isPending && publish.variables === article.id}
                />
              ))}
            </div>
            {!semanticQuery && pagination && pagination.totalPages > 1 && (
              <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', gap: '1rem', marginTop: '1.5rem' }}>
                <Button variant="secondary" size="sm" disabled={!pagination.hasPreviousPage} onClick={() => setPage(current => current - 1)}>Previous</Button>
                <span style={{ color: 'var(--text-muted)', fontSize: '0.8rem' }}>Page {pagination.page} of {pagination.totalPages}</span>
                <Button variant="secondary" size="sm" disabled={!pagination.hasNextPage} onClick={() => setPage(current => current + 1)}>Next</Button>
              </div>
            )}
          </>
        )}
      </div>

      <Modal open={editorOpen} onClose={() => setEditorOpen(false)} title={editing ? 'Edit article' : 'New article'} width={720}>
        <ArticleEditor
          key={editing?.id ?? 'new-article'}
          article={editing}
          onCancel={() => setEditorOpen(false)}
          onSaved={async () => { setEditorOpen(false); await queryClient.invalidateQueries({ queryKey: ['knowledge'] }) }}
        />
      </Modal>

      <Modal open={Boolean(activeArticle)} onClose={() => { setViewing(null); if (articleId) navigate('/knowledge') }} title={activeArticle?.title ?? 'Article'} width={760}>
        {activeArticle && <ArticleDetail article={activeArticle} canManage={canManage} onEdit={() => {
          setViewing(null)
          if (articleId) navigate('/knowledge')
          openEditor(activeArticle)
        }} />}
      </Modal>

      <ConfirmModal
        open={Boolean(archiving)}
        onClose={() => setArchiving(null)}
        onConfirm={() => archiving && archive.mutate(archiving.id)}
        title="Archive article?"
        message={`“${archiving?.title ?? ''}” will be removed from published knowledge search.`}
        confirmLabel="Archive"
        loading={archive.isPending}
      />
    </AppLayout>
  )
}

function ArticleCard({
  article, canManage, onView, onEdit, onPublish, onArchive, publishing,
}: {
  article: KnowledgeArticleDto
  canManage: boolean
  onView: () => void
  onEdit: () => void
  onPublish: () => void
  onArchive: () => void
  publishing: boolean
}) {
  const badge = statusColors[article.status]
  return (
    <article style={{ display: 'flex', flexDirection: 'column', padding: '1.15rem', borderRadius: 'var(--radius-lg)', background: 'var(--bg-card)', border: '1px solid var(--border-subtle)', minHeight: 230 }}>
      <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: '0.5rem', marginBottom: '0.65rem' }}>
        <span style={{ color: 'var(--cyan)', fontSize: '0.7rem', fontWeight: 700, letterSpacing: '0.05em', textTransform: 'uppercase' }}>{article.category}</span>
        <span style={{ color: badge.color, background: badge.bg, borderRadius: 'var(--radius-full)', padding: '2px 9px', fontSize: '0.68rem', fontWeight: 700 }}>{article.status}</span>
      </div>
      <h2 style={{ fontSize: '1rem', lineHeight: 1.4, marginBottom: '0.45rem' }}>{article.title}</h2>
      <p style={{ color: 'var(--text-secondary)', fontSize: '0.8rem', lineHeight: 1.65, overflow: 'hidden', display: '-webkit-box', WebkitLineClamp: 3, WebkitBoxOrient: 'vertical' }}>{article.content}</p>
      <div style={{ marginTop: 'auto', paddingTop: '0.85rem', display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: '0.5rem' }}>
        <span style={{ color: 'var(--text-muted)', fontSize: '0.7rem' }}>v{article.version} · Updated {formatDate(article.updatedAt)}</span>
        <Button size="sm" variant="ghost" onClick={onView}>Read</Button>
      </div>
      {canManage && article.status !== 'Archived' && (
        <div style={{ display: 'flex', gap: '0.45rem', borderTop: '1px solid var(--border-subtle)', paddingTop: '0.65rem', marginTop: '0.55rem' }}>
          <Button size="sm" variant="secondary" onClick={onEdit}>Edit</Button>
          {article.status === 'Draft' && <Button size="sm" onClick={onPublish} loading={publishing}>Publish</Button>}
          <Button size="sm" variant="danger" onClick={onArchive}>Archive</Button>
        </div>
      )}
    </article>
  )
}

function ArticleDetail({ article, canManage, onEdit }: { article: KnowledgeArticleDto; canManage: boolean; onEdit: () => void }) {
  const badge = statusColors[article.status]
  return (
    <div>
      <div style={{ display: 'flex', gap: '0.6rem', alignItems: 'center', marginBottom: '1rem' }}>
        <span style={{ color: 'var(--cyan)', fontSize: '0.75rem', fontWeight: 700, textTransform: 'uppercase' }}>{article.category}</span>
        <span style={{ color: badge.color, background: badge.bg, borderRadius: 'var(--radius-full)', padding: '2px 9px', fontSize: '0.68rem', fontWeight: 700 }}>{article.status}</span>
        <span style={{ color: 'var(--text-muted)', fontSize: '0.72rem' }}>Version {article.version}</span>
      </div>
      <div style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', color: 'var(--text-secondary)', lineHeight: 1.8, fontSize: '0.9rem' }}>{article.content}</div>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.8rem', borderTop: '1px solid var(--border-subtle)', paddingTop: '0.9rem', marginTop: '1.2rem' }}>
        <span style={{ color: 'var(--text-muted)', fontSize: '0.72rem' }}>{article.status === 'Published' ? `Published ${formatDate(article.publishedAt)}` : `Updated ${formatDate(article.updatedAt)}`}</span>
        {canManage && article.status !== 'Archived' && <Button size="sm" variant="secondary" onClick={onEdit}>Edit article</Button>}
      </div>
    </div>
  )
}

function ArticleEditor({ article, onCancel, onSaved }: { article: KnowledgeArticleDto | null; onCancel: () => void; onSaved: () => void | Promise<void> }) {
  const [title, setTitle] = useState(article?.title ?? '')
  const [category, setCategory] = useState(article?.category ?? '')
  const [content, setContent] = useState(article?.content ?? '')
  const [error, setError] = useState('')
  const save = useMutation({
    mutationFn: () => article
      ? knowledgeApi.update(article.id, { title, category, content })
      : knowledgeApi.create({ title, category, content }),
    onSuccess: onSaved,
    onError: err => setError(getApiError(err)),
  })

  return (
    <form onSubmit={event => { event.preventDefault(); setError(''); save.mutate() }} style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
      {error && <p role="alert" style={{ color: '#f87171', fontSize: '0.82rem' }}>{error}</p>}
      <Input label="Title" value={title} onChange={event => setTitle(event.target.value)} maxLength={300} required />
      <Input label="Category" value={category} onChange={event => setCategory(event.target.value)} maxLength={100} placeholder="e.g. Billing, Account access" required />
      <TextArea label="Article content" value={content} onChange={event => setContent(event.target.value)} rows={12} required />
      {article?.status === 'Published' && <p style={{ color: 'var(--text-muted)', fontSize: '0.75rem' }}>Saving creates a new version and queues its search index update.</p>}
      <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.6rem', marginTop: '0.35rem' }}>
        <Button type="button" variant="secondary" onClick={onCancel}>Cancel</Button>
        <Button type="submit" loading={save.isPending}>{article ? 'Save changes' : 'Create draft'}</Button>
      </div>
    </form>
  )
}
