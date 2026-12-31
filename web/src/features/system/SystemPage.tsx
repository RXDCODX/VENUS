import { useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { DashboardStats } from '../../api/types'
import { useI18n } from '../../i18n/I18nContext'

export default function SystemPage() {
  const { t, healthLabel } = useI18n()
  const { data } = useQuery({
    queryKey: ['dashboard'],
    queryFn: async () => (await api.get<DashboardStats>('/api/v1/dashboard/stats')).data,
    refetchInterval: 30000,
  })

  return (
    <div className="space-y-6 max-w-3xl">
      <h1 className="text-2xl font-semibold">{t.system.title}</h1>
      <div className="bg-slate-900 border border-slate-800 rounded-lg p-4 space-y-3">
        <h2 className="font-semibold">{t.system.healthTitle}</h2>
        <div className="grid gap-2">
          {Object.entries(data?.componentHealth || {}).map(([k, v]) => (
            <div key={k} className="flex items-center justify-between bg-slate-950 border border-slate-800 rounded px-3 py-2 text-sm">
              <span>{k}</span>
              <span className={v === 'ok' || v === 'configured' ? 'text-emerald-400' : 'text-amber-400'}>{healthLabel(v)}</span>
            </div>
          ))}
        </div>
      </div>
      <div className="bg-slate-900 border border-slate-800 rounded-lg p-4 space-y-2 text-sm text-slate-300">
        <h2 className="font-semibold text-slate-100">{t.system.notesTitle}</h2>
        <ul className="list-disc pl-5 space-y-1 text-slate-400">
          <li>{t.system.notes.swaggerPrefix} <code>/swagger</code>.</li>
          <li>{t.system.notes.healthEndpointsPrefix} <code>/health/live</code>, <code>/health/ready</code>.</li>
          <li>{t.system.notes.deliveryUnknown}</li>
          <li>{t.system.notes.secrets}</li>
          <li>{t.system.notes.quartz}</li>
        </ul>
      </div>
    </div>
  )
}
