import { useEffect } from 'react'
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { LoginPage } from '@/features/auth/LoginPage'
import { RegisterPage } from '@/features/auth/RegisterPage'
import { ForgotPasswordPage, SetPasswordPage } from '@/features/auth/AccountRecoveryPages'
import { AccountSecurityPage } from '@/features/auth/AccountSecurityPage'
import { TicketListPage } from '@/features/tickets/TicketListPage'
import { TicketDetailPage } from '@/features/tickets/TicketDetailPage'
import { UsersPage } from '@/features/admin/UsersPage'
import { CustomersPage } from '@/features/admin/CustomersPage'
import { TeamsPage } from '@/features/admin/TeamsPage'
import { KnowledgePage } from '@/features/knowledge/KnowledgePage'
import { SlaPoliciesPage } from '@/features/admin/SlaPoliciesPage'
import { OutboxPage } from '@/features/admin/OutboxPage'
import { NotificationsPage } from '@/features/notifications/NotificationsPage'
import { AnalyticsPage } from '@/features/analytics/AnalyticsPage'
import { CustomerPortalPage } from '@/features/portal/CustomerPortalPage'
import { ProtectedRoute, PublicRoute, AdminRoute, CustomerRoute, AuthenticatedRoute } from '@/router/guards'
import { useAuthStore } from '@/stores/authStore'
import { useOrgStore } from '@/stores/orgStore'

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      retry: 1,
    },
  },
})

function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <BrowserRouter>
        <OrgSettingsBootstrap />
        <Routes>
          {/* Public routes (redirect to /tickets if already logged in) */}
          <Route element={<PublicRoute />}>
            <Route path="/login"    element={<LoginPage />} />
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
            <Route path="/tickets"    element={<TicketListPage />} />
            <Route path="/tickets/:id" element={<TicketDetailPage />} />
            <Route path="/knowledge" element={<KnowledgePage />} />
            <Route path="/knowledge/:articleId" element={<KnowledgePage />} />
            <Route path="/notifications" element={<NotificationsPage />} />
            <Route path="/analytics" element={<AnalyticsPage />} />
          </Route>

          {/* Admin / Manager only */}
          <Route element={<AdminRoute />}>
            <Route path="/admin/users"     element={<UsersPage />} />
            <Route path="/admin/customers" element={<CustomersPage />} />
            <Route path="/admin/teams"     element={<TeamsPage />} />
            <Route path="/admin/sla" element={<SlaPoliciesPage />} />
            <Route path="/admin/outbox" element={<OutboxPage />} />
          </Route>

          {/* Fallback */}
          <Route path="/" element={<Navigate to="/tickets" replace />} />
          <Route path="*" element={<Navigate to="/tickets" replace />} />
        </Routes>
      </BrowserRouter>
    </QueryClientProvider>
  )
}

/** Fetch org settings (incl. timezone) once per authenticated session. */
function OrgSettingsBootstrap() {
  const isAuthenticated = useAuthStore(state => state.isAuthenticated)
  const { loaded, fetchSettings } = useOrgStore()
  useEffect(() => {
    if (isAuthenticated && !loaded) void fetchSettings()
  }, [isAuthenticated, loaded, fetchSettings])
  return null
}

export default App
