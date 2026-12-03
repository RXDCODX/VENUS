import { useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { DashboardStats } from '../../api/types'

function Stat({ label, value }: { label: string; value: string | number }) {
  return (
    <div className="bg-slate-900 border border-slate-800 rounded-lg p-4">
      <div className="text-sm text-slate-400">{label}</div>
      <div className="text-2xl font-semibold mt-1">{value}</div>
    </div>
  )
}

export default function DashboardPage() {
  const { data, isLoading, error } = useQuery({
    queryKey: ['dashboard'],
    queryFn: async () => (await api.get<DashboardStats>('/api/v1/dashboard/stats')).data,
    refetchInterval: 15000,
  })

  if (isLoading) return <div className="text-slate-400">Loading dashboard...</div>
  if (error || !data) return <div className="text-red-400">Failed to load dashboard.</div>

  return (
    <div className="space-y-6">
      <h1 className="text-2xl font-semibold">Dashboard</h1>
      <div className="grid grid-cols-2 md:grid-cols-3 lg:grid-cols-5 gap-4">
        <Stat label="Active configs" value={data.activeConfigs} />
        <Stat label="Queued" value={data.queuedPublications} />
        <Stat label="Published (24h)" value={data.publishedLast24h} />
        <Stat label="Failed (24h)" value={data.failedLast24h} />
        <Stat label="DELIVERY_UNKNOWN" value={data.deliveryUnknown} />
      </div>
      <div className="bg-slate-900 border border-slate-800 rounded-lg p-4">
        <h2 className="font-semibold mb-3">Components</h2>
        <div className="grid grid-cols-2 md:grid-cols-3 gap-2 text-sm">
          {Object.entries(data.componentHealth || {}).map(([k, v]) => (
            <div key={k} className="flex items-center justify-between bg-slate-950 border border-slate-800 rounded px-3 py-2">
              <span className="text-slate-300">{k}</span>
              <span className={v === 'ok' || v === 'configured' ? 'text-emerald-400' : v === 'unknown' ? 'text-slate-400' : 'text-amber-400'}>{v}</span>
            </div>
          ))}
        </div>
        <div className="text-sm text-slate-400 mt-3">Last publish: {data.lastPublishAt || '—'}</div>
      </div>
    </div>
  )
}
