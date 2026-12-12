import { useState } from 'react'
import type { FormEvent } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { knowledgeApi } from '@/api/knowledge'
import type { KnowledgeArticleDto } from '@/types'
import { useAuthStore } from '@/stores/authStore'
import { AppLayout, PageHeader } from '@/components/layout/AppLayout'
import { Button } from '@/components/ui/Button'
import { Input, Select, TextArea } from '@/components/ui/Input'
import { ConfirmModal, Modal } from '@/components/ui/Modal'
import { EmptyState, ErrorState } from '@/components/ui/EmptyState'
import { PageSpinner } from '@/components/ui/Spinner'
import { formatDate, getApiError } from '@/utils/format'

export function KnowledgePage() {
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const { articleId } = useParams()
  const user = useAuthStore((state) => state.user)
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
  const activeArticle = viewing ?? (articleId ? (linkedArticle ?? null) : null)

  const articles = semanticQuery ? (searchQuery.data?.data?.data ?? []) : (listQuery.data?.data?.data ?? [])
  const pagination = listQuery.data?.data?.pagination
  const loading = semanticQuery ? searchQuery.isLoading : listQuery.isLoading
  const isError = semanticQuery ? searchQuery.isError : listQuery.isError
  const refetch = semanticQuery ? searchQuery.refetch : listQuery.refetch

  const publish = useMutation({
    mutationFn: knowledgeApi.publish,
    onSuccess: async () => {
      setActionError('')
      await queryClient.invalidateQueries({ queryKey: ['knowledge'] })
    },
    onError: (error) => setActionError(getApiError(error)),
  })
  const archive = useMutation({
    mutationFn: (id: string) => knowledgeApi.archive(id),
    onSuccess: async () => {
      setArchiving(null)
      setActionError('')
      await queryClient.invalidateQueries({ queryKey: ['knowledge'] })
    },
    onError: (error) => setActionError(getApiError(error)),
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
      <div className="knowledge-page">
        <PageHeader
          title="Knowledge base"
          subtitle="Search approved guidance and manage your team's support articles."
          action={
            canManage ? (
              <Button onClick={() => openEditor()} icon={<span>＋</span>}>
                New article
              </Button>
            ) : undefined
          }
        />

        <form onSubmit={applySearch} className="search-bar">
          <Input
            aria-label="Search knowledge articles"
            placeholder="Search published guidance…"
            value={searchInput}
            onChange={(event) => setSearchInput(event.target.value)}
          />
          <Button type="submit" variant="secondary" disabled={!searchInput.trim()}>
            Search
          </Button>
          {semanticQuery && (
            <Button type="button" variant="ghost" onClick={clearSearch}>
              Clear
            </Button>
          )}
        </form>

        {!semanticQuery && (
          <div className="knowledge-filter">
            <Select
              label="Status"
              value={status}
              onChange={(value) => {
                setStatus(value)
                setPage(1)
              }}
              placeholder="All statuses"
              options={[
                { value: 'Draft', label: 'Draft' },
                { value: 'Published', label: 'Published' },
                { value: 'Archived', label: 'Archived' },
              ]}
            />
          </div>
        )}

        {actionError && (
          <div role="alert" className="form-error mb-1">
            {actionError}
          </div>
        )}
        {loading && <PageSpinner />}
        {isError && (
          <ErrorState
            message="Knowledge articles could not be loaded."
            onRetry={() => {
              void refetch()
            }}
          />
        )}
        {articleId && articleQuery.isLoading && <PageSpinner />}
        {articleId && articleQuery.isError && (
          <ErrorState
            message="This knowledge article could not be loaded."
            onRetry={() => {
              void articleQuery.refetch()
            }}
          />
        )}

        {!loading && !isError && articles.length === 0 && (
          <EmptyState
            icon="📚"
            title={semanticQuery ? 'No matching published articles' : 'No articles found'}
            description={
              semanticQuery
                ? 'Try different words or clear the search to browse the knowledge base.'
                : 'Create a draft article to start building your support knowledge base.'
            }
            action={
              canManage && !semanticQuery ? (
                <Button variant="secondary" size="sm" onClick={() => openEditor()}>
                  Create an article
                </Button>
              ) : undefined
            }
          />
        )}

        {!loading && !isError && articles.length > 0 && (
          <>
            {semanticQuery && (
              <p className="knowledge-search-label">Semantic results for "{semanticQuery}"</p>
            )}
            <div className="knowledge-grid">
              {articles.map((article) => (
                <ArticleCard
                  key={article.id}
                  article={article}
                  canManage={canManage}
                  onView={() => setViewing(article)}
                  onEdit={() => openEditor(article)}
                  onPublish={() => {
                    setActionError('')
                    publish.mutate(article.id)
                  }}
                  onArchive={() => setArchiving(article)}
                  publishing={publish.isPending && publish.variables === article.id}
                />
              ))}
            </div>
            {!semanticQuery && pagination && pagination.totalPages > 1 && (
              <div className="pagination">
                <Button
                  variant="secondary"
                  size="sm"
                  disabled={!pagination.hasPreviousPage}
                  onClick={() => setPage((current) => current - 1)}
                >
                  Previous
                </Button>
                <span className="pagination-label">
                  Page {pagination.page} of {pagination.totalPages}
                </span>
                <Button
                  variant="secondary"
                  size="sm"
                  disabled={!pagination.hasNextPage}
                  onClick={() => setPage((current) => current + 1)}
                >
                  Next
                </Button>
              </div>
            )}
          </>
        )}
      </div>

      <Modal
        open={editorOpen}
        onClose={() => setEditorOpen(false)}
        title={editing ? 'Edit article' : 'New article'}
        width={720}
      >
        <ArticleEditor
          key={editing?.id ?? 'new-article'}
          article={editing}
          onCancel={() => setEditorOpen(false)}
          onSaved={async () => {
            setEditorOpen(false)
            await queryClient.invalidateQueries({ queryKey: ['knowledge'] })
          }}
        />
      </Modal>

      <Modal
        open={Boolean(activeArticle)}
        onClose={() => {
          setViewing(null)
          if (articleId) navigate('/knowledge')
        }}
        title={activeArticle?.title ?? 'Article'}
        width={760}
      >
        {activeArticle && (
          <ArticleDetail
            article={activeArticle}
            canManage={canManage}
            onEdit={() => {
              setViewing(null)
              if (articleId) navigate('/knowledge')
              openEditor(activeArticle)
            }}
          />
        )}
      </Modal>

      <ConfirmModal
        open={Boolean(archiving)}
        onClose={() => setArchiving(null)}
        onConfirm={() => archiving && archive.mutate(archiving.id)}
        title="Archive article?"
        message={`"${archiving?.title ?? ''}" will be removed from published knowledge search.`}
        confirmLabel="Archive"
        loading={archive.isPending}
      />
    </AppLayout>
  )
}

function ArticleCard({
  article,
  canManage,
  onView,
  onEdit,
  onPublish,
  onArchive,
  publishing,
}: {
  article: KnowledgeArticleDto
  canManage: boolean
  onView: () => void
  onEdit: () => void
  onPublish: () => void
  onArchive: () => void
  publishing: boolean
}) {
  return (
    <article className="article-card">
      <div className="article-card-meta">
        <span className="article-category">{article.category}</span>
        <span data-article-status={article.status} className="article-status">
          {article.status}
        </span>
      </div>
      <h2 className="article-title">{article.title}</h2>
      <p className="article-excerpt">
        {article.content
          .replace(/^#+ .+$/gm, '')
          .replace(/\*\*/g, '')
          .trim()}
      </p>
      <div className="article-footer">
        <span className="article-version">
          v{article.version} · Updated {formatDate(article.updatedAt)}
        </span>
        <Button size="sm" variant="ghost" onClick={onView}>
          Read
        </Button>
      </div>
      {canManage && article.status !== 'Archived' && (
        <div className="article-actions">
          <Button size="sm" variant="secondary" onClick={onEdit}>
            Edit
          </Button>
          {article.status === 'Draft' && (
            <Button size="sm" onClick={onPublish} loading={publishing}>
              Publish
            </Button>
          )}
          <Button size="sm" variant="danger" onClick={onArchive}>
            Archive
          </Button>
        </div>
      )}
    </article>
  )
}

function ArticleDetail({
  article,
  canManage,
  onEdit,
}: {
  article: KnowledgeArticleDto
  canManage: boolean
  onEdit: () => void
}) {
  return (
    <div>
      <div className="article-detail-meta">
        <span className="article-category">{article.category}</span>
        <span data-article-status={article.status} className="article-status">
          {article.status}
        </span>
        <span className="text-muted-sm">Version {article.version}</span>
      </div>
      <ArticleBody text={article.content} />
      <div className="article-detail-footer">
        <span className="text-muted-sm">
          {article.status === 'Published'
            ? `Published ${formatDate(article.publishedAt)}`
            : `Updated ${formatDate(article.updatedAt)}`}
        </span>
        {canManage && article.status !== 'Archived' && (
          <Button size="sm" variant="secondary" onClick={onEdit}>
            Edit article
          </Button>
        )}
      </div>
    </div>
  )
}

function ArticleEditor({
  article,
  onCancel,
  onSaved,
}: {
  article: KnowledgeArticleDto | null
  onCancel: () => void
  onSaved: () => void | Promise<void>
}) {
  const [title, setTitle] = useState(article?.title ?? '')
  const [category, setCategory] = useState(article?.category ?? '')
  const [content, setContent] = useState(article?.content ?? '')
  const [preview, setPreview] = useState(false)
  const [error, setError] = useState('')

  const save = useMutation({
    mutationFn: () =>
      article
        ? knowledgeApi.update(article.id, { title, category, content })
        : knowledgeApi.create({ title, category, content }),
    onSuccess: onSaved,
    onError: (err) => setError(getApiError(err)),
  })

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault()
        setError('')
        save.mutate()
      }}
      className="form-stack"
    >
      {error && (
        <p role="alert" className="form-error">
          {error}
        </p>
      )}
      <div className="knowledge-editor-tabs" role="group" aria-label="Article editor view">
        <Button
          type="button"
          variant={preview ? 'secondary' : 'primary'}
          size="sm"
          aria-pressed={!preview}
          onClick={() => setPreview(false)}
        >
          Edit
        </Button>
        <Button
          type="button"
          variant={preview ? 'primary' : 'secondary'}
          size="sm"
          aria-pressed={preview}
          onClick={() => setPreview(true)}
        >
          Preview
        </Button>
      </div>
      {preview ? (
        <article className="knowledge-preview">
          <span>{category || 'Uncategorized'}</span>
          <h2>{title || 'Untitled article'}</h2>
          <ArticleBody text={content || 'Article content preview appears here.'} />
        </article>
      ) : (
        <>
          <Input
            label="Title"
            value={title}
            onChange={(event) => setTitle(event.target.value)}
            maxLength={300}
            required
          />
          <Input
            label="Category"
            value={category}
            onChange={(event) => setCategory(event.target.value)}
            maxLength={100}
            placeholder="e.g. Billing, Account access"
            required
          />
          <TextArea
            label="Article content"
            value={content}
            onChange={(event) => setContent(event.target.value)}
            rows={12}
            required
          />
        </>
      )}
      {article?.status === 'Published' && (
        <p className="field-hint">Saving creates a new version and queues its search index update.</p>
      )}
      <div className="form-actions">
        <Button type="button" variant="secondary" onClick={onCancel}>
          Cancel
        </Button>
        <Button type="submit" loading={save.isPending}>
          {article ? 'Save changes' : 'Create draft'}
        </Button>
      </div>
    </form>
  )
}

function ArticleBody({ text }: { text: string }) {
  return (
    <div className="article-body">
      {text.split('\n').map((line, i) => {
        const Tag = line.startsWith('# ') ? 'h2' : line.startsWith('## ') ? 'h3' : 'p'
        const copy = line.replace(/^#{1,2} /, '').replace(/^- /, '• ')
        return (
          <Tag key={i}>
            {copy
              .split(/(\*\*[^*]+\*\*|\x60[^\x60]+\x60)/g)
              .map((part, j) =>
                part.startsWith('**') ? (
                  <strong key={j}>{part.slice(2, -2)}</strong>
                ) : part.startsWith(String.fromCharCode(96)) ? (
                  <code key={j}>{part.slice(1, -1)}</code>
                ) : (
                  part
                ),
              )}
          </Tag>
        )
      })}
    </div>
  )
}
