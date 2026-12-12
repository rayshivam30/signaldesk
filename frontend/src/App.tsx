import { lazy, Suspense, useEffect, useState } from 'react'
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { LandingPage } from '@/features/LandingPage'
import { LoginPage } from '@/features/auth/LoginPage'
import { RegisterPage } from '@/features/auth/RegisterPage'
import { ForgotPasswordPage, SetPasswordPage } from '@/features/auth/AccountRecoveryPages'
import { AccountSecurityPage } from '@/features/auth/AccountSecurityPage'
import { ProtectedRoute, PublicRoute, AdminRoute, CustomerRoute, AuthenticatedRoute } from '@/router/guards'
import { useAuthStore } from '@/stores/authStore'
import { useOrgStore } from '@/stores/orgStore'

const TicketListPage = lazy(() =>
  import('@/features/tickets/TicketListPage').then((m) => ({ default: m.TicketListPage })),
)
const TicketDetailPage = lazy(() =>
  import('@/features/tickets/TicketDetailPage').then((m) => ({ default: m.TicketDetailPage })),
)
const SettingsPage = lazy(() =>
  import('@/features/admin/SettingsPage').then((m) => ({ default: m.SettingsPage })),
)
const UsersPage = lazy(() => import('@/features/admin/UsersPage').then((m) => ({ default: m.UsersPage })))
const CustomersPage = lazy(() =>
  import('@/features/admin/CustomersPage').then((m) => ({ default: m.CustomersPage })),
)
const TeamsPage = lazy(() => import('@/features/admin/TeamsPage').then((m) => ({ default: m.TeamsPage })))
const KnowledgePage = lazy(() =>
  import('@/features/knowledge/KnowledgePage').then((m) => ({ default: m.KnowledgePage })),
)
const SlaPoliciesPage = lazy(() =>
  import('@/features/admin/SlaPoliciesPage').then((m) => ({ default: m.SlaPoliciesPage })),
)
const OutboxPage = lazy(() => import('@/features/admin/OutboxPage').then((m) => ({ default: m.OutboxPage })))
const NotificationsPage = lazy(() =>
  import('@/features/notifications/NotificationsPage').then((m) => ({ default: m.NotificationsPage })),
)
const AnalyticsPage = lazy(() =>
  import('@/features/analytics/AnalyticsPage').then((m) => ({ default: m.AnalyticsPage })),
)
const CustomerPortalPage = lazy(() =>
  import('@/features/portal/CustomerPortalPage').then((m) => ({ default: m.CustomerPortalPage })),
)

function App() {
  const user = useAuthStore((state) => state.user)
  return <Session key={user ? user.organizationId + ':' + user.id : 'public'} />
}

function Session() {
  const [queryClient] = useState(
    () =>
      new QueryClient({
        defaultOptions: {
          queries: {
            staleTime: 30_000,
            retry: 1,
          },
        },
      }),
  )

  return (
    <QueryClientProvider client={queryClient}>
      <BrowserRouter>
        <OrgSettingsBootstrap />
        <Suspense
          fallback={
            <div className="page-spinner" role="status">
              Loading workspace…
            </div>
          }
        >
          <Routes>
            {/* Public routes (redirect to /tickets if already logged in) */}
            <Route element={<PublicRoute />}>
              <Route path="/" element={<LandingPage />} />
              <Route path="/login" element={<LoginPage />} />
              <Route path="/register" element={<RegisterPage />} />
              <Route path="/forgot-password" element={<ForgotPasswordPage />} />
              <Route path="/reset-password" element={<SetPasswordPage />} />
              <Route path="/accept-invite" element={<SetPasswordPage />} />
            </Route>

            <Route element={<CustomerRoute />}>
              <Route path="/portal" element={<CustomerPortalPage />} />
            </Route>
            <Route element={<AuthenticatedRoute />}>
              <Route path="/account/security" element={<AccountSecurityPage />} />
            </Route>

            {/* Protected routes */}
            <Route element={<ProtectedRoute />}>
              <Route path="/tickets" element={<TicketListPage />} />
              <Route path="/tickets/:id" element={<TicketDetailPage />} />
              <Route path="/knowledge" element={<KnowledgePage />} />
              <Route path="/knowledge/:articleId" element={<KnowledgePage />} />
              <Route path="/notifications" element={<NotificationsPage />} />
              <Route path="/analytics" element={<AnalyticsPage />} />
            </Route>

            {/* Admin / Manager only */}
            <Route element={<AdminRoute />}>
              <Route path="/admin/settings" element={<SettingsPage />} />
              <Route path="/admin/users" element={<UsersPage />} />
              <Route path="/admin/customers" element={<CustomersPage />} />
              <Route path="/admin/teams" element={<TeamsPage />} />
              <Route path="/admin/sla" element={<SlaPoliciesPage />} />
              <Route path="/admin/outbox" element={<OutboxPage />} />
            </Route>

            {/* Fallback */}
            <Route path="*" element={<Navigate to="/tickets" replace />} />
          </Routes>
        </Suspense>
      </BrowserRouter>
    </QueryClientProvider>
  )
}

/** Fetch org settings (incl. timezone) once per authenticated session. */
function OrgSettingsBootstrap() {
  const account = useAuthStore((state) => state.user)
  const fetchSettings = useOrgStore((state) => state.fetchSettings)
  useEffect(() => {
    if (account && account.role !== 'Customer') void fetchSettings()
    return () => useOrgStore.getState().reset()
  }, [account, fetchSettings])
  return null
}

export default App
