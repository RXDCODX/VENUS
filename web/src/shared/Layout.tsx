import { NavLink, Outlet } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import { useI18n } from '../i18n/I18nContext'
import LocaleSwitcher from '../i18n/LocaleSwitcher'

export default function Layout() {
  const { user, logout } = useAuth()
  const { t } = useI18n()
  const nav = [
    { to: '/', label: t.nav.dashboard, end: true },
    { to: '/configs', label: t.nav.configs },
    { to: '/queue', label: t.nav.queue },
    { to: '/history', label: t.nav.history },
    { to: '/errors', label: t.nav.errors },
    { to: '/system', label: t.nav.system },
  ]
  return (
    <div className="min-h-screen flex bg-slate-950 text-slate-100">
      <aside className="w-56 bg-slate-900 border-r border-slate-800 p-4 flex flex-col">
        <div className="text-lg font-semibold mb-6">VENUS</div>
        <nav className="flex-1 space-y-1">
          {nav.map((n) => (
            <NavLink
              key={n.to}
              to={n.to}
              end={n.end as any}
              className={({ isActive }) =>
                `block px-3 py-2 rounded ${isActive ? 'bg-indigo-600 text-white' : 'text-slate-300 hover:bg-slate-800'}`
              }
            >
              {n.label}
            </NavLink>
          ))}
        </nav>
        <div className="mt-4 border-t border-slate-800 pt-3 text-sm text-slate-400">
          <div className="mb-2">{user?.userName}</div>
          <div className="mb-2"><LocaleSwitcher /></div>
          <button onClick={logout} className="w-full px-3 py-2 rounded bg-slate-800 hover:bg-slate-700 text-left">{t.nav.logout}</button>
        </div>
      </aside>
      <main className="flex-1 p-6 overflow-auto">
        <Outlet />
      </main>
    </div>
  )
}
