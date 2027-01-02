import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { Publication } from '../../api/types'
import { useI18n } from '../../i18n/I18nContext'

export default function ErrorsPage() {
  const qc = useQueryClient()
  const { t, formatDate, formatNumber, statusLabel } = useI18n()
  const { data, isLoading } = useQuery({
    queryKey: ['queue-errors'],
    queryFn: async () => (await api.get<Publication[]>('/api/v1/queue')).data,
    refetchInterval: 10000,
  })

  const resolve = useMutation({
    mutationFn: async ({ id, action, messageId }: { id: string; action: string; messageId?: string }) =>
      api.post(`/api/v1/publications/${id}/resolve-unknown`, { action, messageId }),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['queue-errors'] }); qc.invalidateQueries({ queryKey: ['dashboard'] }) },
  })
  const retry = useMutation({
    mutationFn: async (id: string) => api.post(`/api/v1/publications/${id}/retry`),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['queue-errors'] }),
  })

  const problems = (data || []).filter(p => ['DeliveryUnknown', 'FailedPermanent', 'RetryWait'].includes(p.status))
  if (isLoading) return <div className="text-slate-400">{t.errors.loading}</div>

  return (
    <div className="space-y-4">
      <h1 className="text-2xl font-semibold">{t.errors.title}</h1>
      <p className="text-sm text-slate-400">{t.errors.description}</p>
      <div className="space-y-3">
        {problems.map(p => (
          <div key={p.id} className="bg-slate-900 border border-slate-800 rounded-lg p-4 flex gap-4">
            {p.candidateId && <img src={`/api/v1/media/preview/${p.candidateId}`} alt="" className="w-24 h-24 object-cover rounded bg-slate-800" />}
            <div className="flex-1 space-y-1">
              <div className="flex items-center gap-2">
                <span className={`px-2 py-1 rounded text-xs ${p.status === 'DeliveryUnknown' ? 'bg-amber-900/50 text-amber-300' : p.status === 'FailedPermanent' ? 'bg-red-900/50 text-red-300' : 'bg-slate-800 text-slate-300'}`}>{statusLabel(p.status)}</span>
                <span className="text-sm text-slate-300">{p.providerKey} #{p.externalPostId}</span>
              </div>
              <div className="text-sm text-slate-400" title={p.lastErrorMessage || undefined}>{p.lastErrorMessage || ''}</div>
              <div className="text-xs text-slate-500">{t.errors.attempts}: {formatNumber(p.attemptCount)} · {t.errors.scheduled}: {formatDate(p.scheduledAt)} · {t.errors.next}: {formatDate(p.nextAttemptAt)}</div>
              <div className="flex flex-wrap gap-2 pt-2">
                {p.status === 'DeliveryUnknown' && (
                  <>
                    <button onClick={() => {
                      const mid = prompt(t.errors.promptMessageId, '')
                      resolve.mutate({ id: p.id, action: 'mark_published', messageId: mid || undefined })
                    }} className="px-3 py-1.5 rounded bg-emerald-900/50 hover:bg-emerald-900 text-emerald-200 text-sm">{t.errors.markPublished}</button>
                    <button onClick={() => { if (confirm(t.errors.confirmCancel)) resolve.mutate({ id: p.id, action: 'cancel' }) }} className="px-3 py-1.5 rounded bg-slate-800 hover:bg-slate-700 text-sm">{t.errors.cancel}</button>
                    <button onClick={() => { if (confirm(t.errors.confirmRetryOnce)) resolve.mutate({ id: p.id, action: 'retry_once' }) }} className="px-3 py-1.5 rounded bg-amber-900/40 hover:bg-amber-900/70 text-amber-200 text-sm">{t.errors.retryOnce}</button>
                  </>
                )}
                {(p.status === 'FailedPermanent' || p.status === 'RetryWait') && (
                  <button onClick={() => retry.mutate(p.id)} className="px-3 py-1.5 rounded bg-indigo-900/50 hover:bg-indigo-900 text-indigo-200 text-sm">{t.errors.retry}</button>
                )}
              </div>
            </div>
          </div>
        ))}
        {problems.length === 0 && <div className="text-slate-400 bg-slate-900 border border-slate-800 rounded-lg p-6 text-center">{t.errors.empty}</div>}
      </div>
    </div>
  )
}
