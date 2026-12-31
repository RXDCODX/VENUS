import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { Publication } from '../../api/types'
import { useI18n } from '../../i18n/I18nContext'

export default function QueuePage() {
  const qc = useQueryClient()
  const { t, formatDate, statusLabel, ratingLabel } = useI18n()
  const { data, isLoading } = useQuery({
    queryKey: ['queue'],
    queryFn: async () => (await api.get<Publication[]>('/api/v1/queue')).data,
    refetchInterval: 10000,
  })

  const cancel = useMutation({
    mutationFn: async (id: string) => api.post(`/api/v1/publications/${id}/cancel`),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['queue'] }); qc.invalidateQueries({ queryKey: ['dashboard'] }) },
  })
  const retry = useMutation({
    mutationFn: async (id: string) => api.post(`/api/v1/publications/${id}/retry`),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['queue'] }),
  })

  if (isLoading) return <div className="text-slate-400">{t.queue.loading}</div>

  return (
    <div className="space-y-4">
      <h1 className="text-2xl font-semibold">{t.queue.title}</h1>
      <div className="bg-slate-900 border border-slate-800 rounded-lg overflow-auto">
        <table className="w-full text-sm">
          <thead className="text-slate-400 border-b border-slate-800">
            <tr>
              <th className="p-3 text-left">{t.queue.preview}</th>
              <th className="p-3 text-left">{t.queue.providerPost}</th>
              <th className="p-3 text-left">{t.queue.scheduled}</th>
              <th className="p-3 text-left">{t.queue.status}</th>
              <th className="p-3 text-left">{t.queue.error}</th>
              <th className="p-3 text-left">{t.queue.actions}</th>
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
                  <div className="text-xs text-slate-400">{ratingLabel(p.rating)}</div>
                </td>
                <td className="p-3 text-xs text-slate-300">{formatDate(p.scheduledAt)}</td>
                <td className="p-3"><span className="px-2 py-1 rounded bg-slate-800 text-xs">{statusLabel(p.status)}</span></td>
                <td className="p-3 text-xs text-amber-300 max-w-xs truncate" title={p.lastErrorMessage || ''}>{p.lastErrorCode || ''} {p.lastErrorMessage || ''}</td>
                <td className="p-3 space-x-2">
                  <button onClick={() => cancel.mutate(p.id)} className="px-2 py-1 rounded bg-slate-800 hover:bg-slate-700">{t.queue.cancel}</button>
                  {(p.status === 'FailedPermanent' || p.status === 'RetryWait' || p.status === 'DeliveryUnknown') && (
                    <button onClick={() => retry.mutate(p.id)} className="px-2 py-1 rounded bg-indigo-900/50 hover:bg-indigo-900 text-indigo-200">{t.queue.retry}</button>
                  )}
                </td>
              </tr>
            ))}
            {(data || []).length === 0 && <tr><td colSpan={6} className="p-6 text-center text-slate-400">{t.queue.empty}</td></tr>}
          </tbody>
        </table>
      </div>
    </div>
  )
}
