import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { api } from '../../api/client'
import type { Config } from '../../api/types'
import { useI18n } from '../../i18n/I18nContext'

export default function ConfigsPage() {
  const qc = useQueryClient()
  const { t, formatNumber } = useI18n()
  const { data, isLoading } = useQuery({
    queryKey: ['configs'],
    queryFn: async () => (await api.get<Config[]>('/api/v1/configs')).data,
  })

  const toggle = useMutation({
    mutationFn: async (c: Config) => {
      await api.post(`/api/v1/configs/${c.id}/${c.enabled ? 'disable' : 'enable'}`)
    },
    onSuccess: () => qc.invalidateQueries({ queryKey: ['configs'] }),
  })

  const archive = useMutation({
    mutationFn: async (id: string) => { await api.delete(`/api/v1/configs/${id}`) },
    onSuccess: () => qc.invalidateQueries({ queryKey: ['configs'] }),
  })

  if (isLoading) return <div className="text-slate-400">{t.configs.loading}</div>

  return (
    <div className="space-y-4">
      <div className="flex items-center justify-between">
        <h1 className="text-2xl font-semibold">{t.configs.title}</h1>
        <Link to="/configs/new" className="px-4 py-2 rounded bg-indigo-600 hover:bg-indigo-500">{t.configs.newConfig}</Link>
      </div>
      <div className="bg-slate-900 border border-slate-800 rounded-lg overflow-auto">
        <table className="w-full text-sm">
          <thead className="text-slate-400 border-b border-slate-800">
            <tr>
              <th className="text-left p-3">{t.configs.name}</th>
              <th className="text-left p-3">{t.configs.channel}</th>
              <th className="text-left p-3">{t.configs.providers}</th>
              <th className="text-left p-3">{t.configs.cron}</th>
              <th className="text-left p-3">{t.configs.queue}</th>
              <th className="text-left p-3">{t.configs.status}</th>
              <th className="text-left p-3">{t.configs.actions}</th>
            </tr>
          </thead>
          <tbody>
            {(data || []).map(c => (
              <tr key={c.id} className="border-b border-slate-800/60 hover:bg-slate-800/30">
                <td className="p-3 font-medium"><Link to={`/configs/${c.id}`} className="hover:underline">{c.name}</Link></td>
                <td className="p-3">{c.telegramChatTitle || c.telegramChatId}</td>
                <td className="p-3">{c.providers.filter(p => p.enabled).map(p => p.providerKey).join(', ') || '—'}</td>
                <td className="p-3 font-mono text-xs">{c.cronExpression}</td>
                <td className="p-3">{formatNumber(c.queueCount)}</td>
                <td className="p-3">
                  <span className={`px-2 py-1 rounded text-xs ${c.enabled ? 'bg-emerald-900/50 text-emerald-300' : 'bg-slate-800 text-slate-400'}`}>{c.enabled ? t.configs.enabled : t.configs.disabled}</span>
                </td>
                <td className="p-3 space-x-2">
                  <button onClick={() => toggle.mutate(c)} className="px-2 py-1 rounded bg-slate-800 hover:bg-slate-700">{c.enabled ? t.configs.disable : t.configs.enable}</button>
                  <Link to={`/configs/${c.id}`} className="px-2 py-1 rounded bg-slate-800 hover:bg-slate-700 inline-block">{t.configs.edit}</Link>
                  <button onClick={() => { if (confirm(t.configs.archiveConfirm)) archive.mutate(c.id) }} className="px-2 py-1 rounded bg-red-900/40 hover:bg-red-900/70 text-red-200">{t.configs.archive}</button>
                </td>
              </tr>
            ))}
            {(data || []).length === 0 && (
              <tr><td className="p-6 text-center text-slate-400" colSpan={7}>{t.configs.empty}</td></tr>
            )}
          </tbody>
        </table>
      </div>
    </div>
  )
}
