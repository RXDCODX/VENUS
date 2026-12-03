import { useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { DashboardStats } from '../../api/types'

export default function SystemPage() {
  const { data } = useQuery({
    queryKey: ['dashboard'],
    queryFn: async () => (await api.get<DashboardStats>('/api/v1/dashboard/stats')).data,
    refetchInterval: 30000,
  })

  return (
    <div className="space-y-6 max-w-3xl">
      <h1 className="text-2xl font-semibold">System</h1>
      <div className="bg-slate-900 border border-slate-800 rounded-lg p-4 space-y-3">
        <h2 className="font-semibold">Component health</h2>
        <div className="grid gap-2">
          {Object.entries(data?.componentHealth || {}).map(([k, v]) => (
            <div key={k} className="flex items-center justify-between bg-slate-950 border border-slate-800 rounded px-3 py-2 text-sm">
              <span>{k}</span>
              <span className={v === 'ok' || v === 'configured' ? 'text-emerald-400' : 'text-amber-400'}>{v}</span>
            </div>
          ))}
        </div>
      </div>
      <div className="bg-slate-900 border border-slate-800 rounded-lg p-4 space-y-2 text-sm text-slate-300">
        <h2 className="font-semibold text-slate-100">Notes</h2>
        <ul className="list-disc pl-5 space-y-1 text-slate-400">
          <li>Swagger UI is available in development at <code>/swagger</code>.</li>
          <li>Health endpoints: <code>/health/live</code>, <code>/health/ready</code>.</li>
          <li>DELIVERY_UNKNOWN publications must be resolved manually (no automatic retry) to avoid duplicates.</li>
          <li>Secrets (Telegram bot token, Matoi keys) are configured via environment variables and not shown here.</li>
          <li>Quartz uses ADO JobStore (PostgreSQL). Config triggers are resynced on startup and config changes.</li>
        </ul>
      </div>
    </div>
  )
}
