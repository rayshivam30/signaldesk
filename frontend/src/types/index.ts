// ── Enums (match backend Domain.Enums) ────────────────────────────────────────

export type TicketStatus =
  | 'Open'
  | 'Assigned'
  | 'InProgress'
  | 'WaitingForCustomer'
  | 'Escalated'
  | 'Resolved'
  | 'Closed'

export type TicketPriority = 'Low' | 'Medium' | 'High' | 'Urgent'

export type MessageType = 'CustomerMessage' | 'AgentReply' | 'InternalNote'

export type UserRole = 'OrganizationAdmin' | 'SupportManager' | 'SupportAgent' | 'Customer'

// ── Auth ──────────────────────────────────────────────────────────────────────

export interface UserSummary {
  id: string
  organizationId: string
  email: string
  fullName: string
  role: UserRole
  status: string
}

export interface AuthResponse {
  expiresAt: string
  user: UserSummary
}

export interface MeResponse {
  userId: string
  organizationId: string
  email: string
  name: string
  role: string
}

// ── Ticket ────────────────────────────────────────────────────────────────────

export interface TicketDto {
  version?: number
  resolutionSlaPausedAt?: string | null
  id: string
  ticketNumber: number
  organizationId: string
  customerId: string
  customerName: string
  customerEmail: string
  assignedAgentId: string | null
  assignedAgentName: string | null
  assignedTeamId: string | null
  assignedTeamName: string | null
  subject: string
  description: string
  status: TicketStatus
  priority: TicketPriority
  firstResponseDeadline: string | null
  resolutionDeadline: string | null
  firstRespondedAt: string | null
  resolvedAt: string | null
  createdAt: string
  updatedAt: string
}

export interface TicketMessageDto {
  id: string
  ticketId: string
  senderUserId: string | null
  senderType: string
  messageType: MessageType
  isCustomerVisible: boolean
  body: string
  createdAt: string
}

export interface AiRunDto {
  id: string
  ticketId: string
  organizationId: string
  runType: string
  modelName: string
  modelVersion: string
  parsedOutputJson: string
  tokenUsageTotal: number
  latencyMs: number
  status: string
  errorMessage: string | null
  createdAt: string
}

// Parsed shape from parsedOutputJson
export interface AiParsedOutput {
  detectedCategory?: string
  detectedSentiment?: string
  urgencyScore?: number
  keySummaryPoints?: string[]
  suggestedResponseDraft?: string
  knowledgeSources?: Array<{ id: string; version: number; title: string }>
}

// ── Customer ──────────────────────────────────────────────────────────────────

export interface CustomerDto {
  id: string
  organizationId: string
  email: string
  name: string
  company: string
  tier: string
  createdAt: string
}

// ── Team ──────────────────────────────────────────────────────────────────────

export interface TeamDto {
  id: string
  organizationId: string
  name: string
  description: string
  createdAt: string
}

// ── User ──────────────────────────────────────────────────────────────────────

export interface UserDto {
  id: string
  organizationId: string
  email: string
  fullName: string
  role: UserRole
  status: string
  teamId: string | null
  createdAt: string
}

// ── Knowledge ────────────────────────────────────────────────────────────────

export type ArticleStatus = 'Draft' | 'Published' | 'Archived'

export interface KnowledgeArticleDto {
  id: string
  organizationId: string
  title: string
  category: string
  content: string
  status: ArticleStatus
  version: number
  publishedAt: string | null
  createdAt: string
  updatedAt: string
}

export interface SlaPolicyDto {
  customerTier: 'Standard' | 'Premium' | 'Enterprise'
  priority: TicketPriority
  firstResponseMinutes: number
  resolutionMinutes: number
}

export interface NotificationDto {
  id: string
  ticketId: string
  eventType: string
  title: string
  message: string
  createdAt: string
  readAt: string | null
}

// ── Common API wrappers ───────────────────────────────────────────────────────

export interface ApiResponse<T> {
  data: T
}

// Matches backend PagedResult<T>: { data: T[], pagination: { ... } }
export interface PagedResult<T> {
  data: T[]
  pagination: {
    page: number
    pageSize: number
    totalCount: number
    totalPages: number
    hasNextPage: boolean
    hasPreviousPage: boolean
  }
}
