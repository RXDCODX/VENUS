import { Navigate, Route, Routes } from 'react-router-dom'
import { AuthProvider, useAuth } from './auth/AuthContext'
import Layout from './shared/Layout'
import LoginPage from './features/auth/LoginPage'
import DashboardPage from './features/dashboard/DashboardPage'
import ConfigsPage from './features/configs/ConfigsPage'
import ConfigFormPage from './features/configs/ConfigFormPage'
import QueuePage from './features/queue/QueuePage'
import HistoryPage from './features/history/HistoryPage'
import ErrorsPage from './features/errors/ErrorsPage'
import SystemPage from './features/system/SystemPage'
import { useI18n } from './i18n/I18nContext'

function Protected({ children }: { children: React.ReactNode }) {
  const { user, loading } = useAuth()
  const { t } = useI18n()
  if (loading) return <div className="p-8 text-gray-400">{t.common.loading}</div>
  if (!user) return <Navigate to="/login" replace />
  return <>{children}</>
}

function AppRoutes() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/" element={<Protected><Layout /></Protected>}>
        <Route index element={<DashboardPage />} />
        <Route path="configs" element={<ConfigsPage />} />
        <Route path="configs/new" element={<ConfigFormPage />} />
        <Route path="configs/:id" element={<ConfigFormPage />} />
        <Route path="queue" element={<QueuePage />} />
        <Route path="history" element={<HistoryPage />} />
        <Route path="errors" element={<ErrorsPage />} />
        <Route path="system" element={<SystemPage />} />
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  )
}

export default function App() {
  return (
    <AuthProvider>
      <AppRoutes />
    </AuthProvider>
  )
}
