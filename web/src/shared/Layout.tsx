import { NavLink, Outlet } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'

const nav = [
  { to: '/', label: 'Dashboard', end: true },
  { to: '/configs', label: 'Configs' },
  { to: '/queue', label: 'Queue' },
  { to: '/history', label: 'History' },
  { to: '/errors', label: 'Errors' },
  { to: '/system', label: 'System' },
]

export default function Layout() {
  const { user, logout } = useAuth()
  return (
    <div className="min-h-screen flex bg-slate-950 text-slate-100">
      <aside className="w-56 bg-slate-900 border-r border-slate-800 p-4 flex flex-col">
        <div className="text-lg font-semibold mb-6">Booru Autoposter</div>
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
          <button onClick={logout} className="w-full px-3 py-2 rounded bg-slate-800 hover:bg-slate-700 text-left">Logout</button>
        </div>
      </aside>
      <main className="flex-1 p-6 overflow-auto">
        <Outlet />
      </main>
    </div>
  )
}
