import { Navigate, Outlet, useLocation } from 'react-router-dom'
import { useAuthStore } from '@/stores/authStore'

export function ProtectedRoute() {
  const { isAuthenticated, user } = useAuthStore()
  if (!isAuthenticated) return <Navigate to="/login" replace />
  if (user?.role === 'Customer') return <Navigate to="/portal" replace />
  return <Outlet />
}

export function PublicRoute() {
  const { isAuthenticated } = useAuthStore()
  const user = useAuthStore((state) => state.user)
  if (isAuthenticated) return <Navigate to={user?.role === 'Customer' ? '/portal' : '/tickets'} replace />
  return <Outlet />
}

export function CustomerRoute() {
  const location = useLocation()
  const { user, isAuthenticated } = useAuthStore()
  if (!isAuthenticated) return <Navigate to={'/login' + location.search} replace />
  if (user?.role !== 'Customer') return <Navigate to="/tickets" replace />
  return <Outlet />
}

export function AuthenticatedRoute() {
  const isAuthenticated = useAuthStore((state) => state.isAuthenticated)
  if (!isAuthenticated) return <Navigate to="/login" replace />
  return <Outlet />
}

export function AdminRoute() {
  const { user, isAuthenticated } = useAuthStore()
  if (!isAuthenticated) return <Navigate to="/login" replace />
  const allowed = user?.role === 'OrganizationAdmin' || user?.role === 'SupportManager'
  if (!allowed) return <Navigate to="/tickets" replace />
  return <Outlet />
}
