import { useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { Publication } from '../../api/types'
import { useI18n } from '../../i18n/I18nContext'

export default function HistoryPage() {
  const { t, formatDate, formatNumber, statusLabel } = useI18n()
  const { data, isLoading } = useQuery({
    queryKey: ['history'],
    queryFn: async () => (await api.get<Publication[]>('/api/v1/history')).data,
  })

  if (isLoading) return <div className="text-slate-400">{t.history.loading}</div>

  return (
    <div className="space-y-4">
      <h1 className="text-2xl font-semibold">{t.history.title}</h1>
      <div className="bg-slate-900 border border-slate-800 rounded-lg overflow-auto">
        <table className="w-full text-sm">
          <thead className="text-slate-400 border-b border-slate-800">
            <tr>
              <th className="p-3 text-left">{t.history.preview}</th>
              <th className="p-3 text-left">{t.history.providerPost}</th>
              <th className="p-3 text-left">{t.history.published}</th>
              <th className="p-3 text-left">{t.history.status}</th>
              <th className="p-3 text-left">{t.history.message}</th>
              <th className="p-3 text-left">{t.history.attempts}</th>
            </tr>
          </thead>
          <tbody>
            {(data || []).map(p => (
              <tr key={p.id} className="border-b border-slate-800/60">
                <td className="p-3 w-24">
                  {p.candidateId ? <img src={`/api/v1/media/preview/${p.candidateId}`} alt="" className="w-20 h-20 object-cover rounded bg-slate-800" loading="lazy" /> : null}
                </td>
                <td className="p-3">
                  <div>{p.providerKey} #{p.externalPostId}</div>
                  {p.sourceUrl && <a href={p.sourceUrl} target="_blank" className="text-xs text-indigo-400 hover:underline">{t.history.source}</a>}
                </td>
                <td className="p-3 text-xs text-slate-300">{formatDate(p.publishedAt || p.createdAt)}</td>
                <td className="p-3"><span className={`px-2 py-1 rounded text-xs ${p.status === 'Published' ? 'bg-emerald-900/50 text-emerald-300' : p.status === 'Cancelled' ? 'bg-slate-800 text-slate-400' : 'bg-red-900/40 text-red-300'}`}>{statusLabel(p.status)}</span></td>
                <td className="p-3 text-xs text-slate-400">{p.telegramMessageId || '—'}</td>
                <td className="p-3">{formatNumber(p.attemptCount)}</td>
              </tr>
            ))}
            {(data || []).length === 0 && <tr><td colSpan={6} className="p-6 text-center text-slate-400">{t.history.empty}</td></tr>}
          </tbody>
        </table>
      </div>
    </div>
  )
}
