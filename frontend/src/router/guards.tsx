import { Navigate, Outlet } from 'react-router-dom'
import { useAuthStore } from '@/stores/authStore'

export function ProtectedRoute() {
  const { isAuthenticated } = useAuthStore()
  if (!isAuthenticated) return <Navigate to="/login" replace />
  return <Outlet />
}

export function PublicRoute() {
  const { isAuthenticated } = useAuthStore()
  if (isAuthenticated) return <Navigate to="/tickets" replace />
  return <Outlet />
}

export function AdminRoute() {
  const { user, isAuthenticated } = useAuthStore()
  if (!isAuthenticated) return <Navigate to="/login" replace />
  const allowed = user?.role === 'OrganizationAdmin' || user?.role === 'SupportManager'
  if (!allowed) return <Navigate to="/tickets" replace />
  return <Outlet />
}
