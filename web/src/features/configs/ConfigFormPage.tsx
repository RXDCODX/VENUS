import { useEffect, useMemo, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { ChannelCheck, Config, ProviderConfig, SearchTestResponse } from '../../api/types'
import { useI18n } from '../../i18n/I18nContext'

const ALL_RATINGS = ['General', 'Sensitive', 'Questionable', 'Explicit']
const DEFAULT_PROVIDERS = ['danbooru', 'gelbooru', 'safebooru', 'yandere', 'konachan', 'rule34']

type FormState = {
  name: string
  telegramChatId: string
  cronExpression: string
  timeZoneId: string
  tagsQuery: string
  allowedRatings: string[]
  unknownRatingPolicy: string
  providerStrategy: string
  maxQueueSize: number
  enabled: boolean
  providers: ProviderConfig[]
}

const empty: FormState = {
  name: '',
  telegramChatId: '',
  cronExpression: '0 0 * ? * *',
  timeZoneId: Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC',
  tagsQuery: '',
  allowedRatings: ['General'],
  unknownRatingPolicy: 'Reject',
  providerStrategy: 'PriorityFailover',
  maxQueueSize: 50,
  enabled: false,
  providers: [{ providerKey: 'danbooru', priority: 0, enabled: true }],
}

export default function ConfigFormPage() {
  const { id } = useParams()
  const isNew = !id
  const nav = useNavigate()
  const qc = useQueryClient()
  const { t, formatDateInTimeZone, ratingLabel } = useI18n()
  const [form, setForm] = useState<FormState>(empty)
  const [error, setError] = useState<string | null>(null)
  const [channel, setChannel] = useState<ChannelCheck | null>(null)
  const [cronPreview, setCronPreview] = useState<string[]>([])
  const [searchResult, setSearchResult] = useState<SearchTestResponse | null>(null)

  const { data: existing } = useQuery({
    queryKey: ['config', id],
    queryFn: async () => (await api.get<Config>(`/api/v1/configs/${id}`)).data,
    enabled: !!id,
  })

  const { data: providersList } = useQuery({
    queryKey: ['providers'],
    queryFn: async () => (await api.get<any[]>('/api/v1/providers')).data,
  })

  const { data: timezones } = useQuery({
    queryKey: ['timezones'],
    queryFn: async () => (await api.get<string[]>('/api/v1/timezones')).data,
  })

  useEffect(() => {
    if (existing) {
      setForm({
        name: existing.name,
        telegramChatId: existing.telegramChatId,
        cronExpression: existing.cronExpression,
        timeZoneId: existing.timeZoneId,
        tagsQuery: existing.tagsQuery,
        allowedRatings: existing.allowedRatings || ['General'],
        unknownRatingPolicy: existing.unknownRatingPolicy || 'Reject',
        providerStrategy: existing.providerStrategy || 'Single',
        maxQueueSize: existing.maxQueueSize || 50,
        enabled: existing.enabled,
        providers: existing.providers?.length ? existing.providers : [{ providerKey: 'danbooru', priority: 0, enabled: true }],
      })
    }
  }, [existing])

  const save = useMutation({
    mutationFn: async () => {
      const payload = { ...form }
      if (isNew) return (await api.post('/api/v1/configs', payload)).data
      return (await api.put(`/api/v1/configs/${id}`, payload)).data
    },
    onSuccess: (data: any) => {
      qc.invalidateQueries({ queryKey: ['configs'] })
      qc.invalidateQueries({ queryKey: ['config', id] })
      nav(`/configs/${data?.id || id}`)
    },
    onError: (e: any) => setError(e?.response?.data?.detail || e?.response?.data?.title || e?.message || t.configForm.saveFailed),
  })

  const checkChannel = async () => {
    setChannel(null)
    try {
      // validate via creating temp logic: use config validate if exists else custom endpoint; easier: create a one-off check by calling search-test style? No direct endpoint except config validate.
      // Use search-test requires providers; instead we can just try to save-time check via a helper call: POST /api/v1/configs/{id}/validate exists but only for existing. For new, we'll do a quick client-side + inform user to save first.
      if (!isNew && id) {
        const res = await api.post<ChannelCheck>(`/api/v1/configs/${id}/validate`)
        setChannel(res.data)
      } else {
        setChannel({ ok: false, canPost: false, error: t.configForm.channelCheckBeforeSave })
      }
    } catch (e: any) {
      setChannel({ ok: false, canPost: false, error: e?.response?.data?.detail || t.configForm.checkFailed })
    }
  }

  const previewCron = async () => {
    try {
      const res = await api.post<{ occurrences: string[] }>('/api/v1/cron/preview', { expression: form.cronExpression, timeZone: form.timeZoneId, count: 5 })
      setCronPreview(res.data.occurrences || [])
    } catch { setCronPreview([]) }
  }

  const testSearch = async () => {
    setSearchResult(null)
    try {
      const res = await api.post<SearchTestResponse>('/api/v1/configs/search-test', {
        providers: form.providers,
        tagsQuery: form.tagsQuery,
        allowedRatings: form.allowedRatings,
        unknownRatingPolicy: form.unknownRatingPolicy,
        providerStrategy: form.providerStrategy,
      })
      setSearchResult(res.data)
    } catch (e: any) {
      setSearchResult({ ok: false, results: [], error: e?.response?.data?.detail || t.configForm.searchFailed })
    }
  }

  const setField = <K extends keyof FormState>(k: K, v: FormState[K]) => setForm(f => ({ ...f, [k]: v }))
  const toggleRating = (r: string) => setForm(f => ({ ...f, allowedRatings: f.allowedRatings.includes(r) ? f.allowedRatings.filter(x => x !== r) : [...f.allowedRatings, r] }))

  const providerOptions = useMemo(() => (providersList || []).map(p => p.key as string), [providersList])
  const tzOptions = timezones || [form.timeZoneId, 'UTC']

  const addProvider = () => setForm(f => ({ ...f, providers: [...f.providers, { providerKey: 'danbooru', priority: f.providers.length, enabled: true }] }))
  const updateProvider = (i: number, patch: Partial<ProviderConfig>) => setForm(f => ({ ...f, providers: f.providers.map((p, idx) => idx === i ? { ...p, ...patch } : p) }))
  const removeProvider = (i: number) => setForm(f => ({ ...f, providers: f.providers.filter((_, idx) => idx !== i) }))
  const moveProvider = (i: number, dir: -1 | 1) => setForm(f => {
    const arr = [...f.providers]; const j = i + dir; if (j < 0 || j >= arr.length) return f; [arr[i], arr[j]] = [arr[j], arr[i]]; return { ...f, providers: arr.map((p, idx) => ({ ...p, priority: idx })) }
  })

  return (
    <div className="space-y-6 max-w-4xl">
      <div className="flex items-center justify-between">
        <h1 className="text-2xl font-semibold">{isNew ? t.configForm.newTitle : t.configForm.editTitle}</h1>
        <button onClick={() => nav('/configs')} className="px-3 py-2 rounded bg-slate-800 hover:bg-slate-700">{t.common.back}</button>
      </div>
      {error && <div className="text-sm text-red-400 bg-red-950/40 border border-red-900 rounded p-3">{error}</div>}

      <section className="bg-slate-900 border border-slate-800 rounded-lg p-4 space-y-4">
        <h2 className="font-semibold">{t.configForm.basics}</h2>
        <div className="grid md:grid-cols-2 gap-4">
          <div>
            <label className="block text-sm text-slate-400 mb-1">{t.configForm.name}</label>
            <input value={form.name} onChange={e => setField('name', e.target.value)} className="w-full px-3 py-2 rounded bg-slate-950 border border-slate-700" />
          </div>
          <div>
            <label className="block text-sm text-slate-400 mb-1">{t.configForm.telegramChatId}</label>
            <div className="flex gap-2">
              <input value={form.telegramChatId} onChange={e => setField('telegramChatId', e.target.value)} className="flex-1 px-3 py-2 rounded bg-slate-950 border border-slate-700" />
              <button type="button" onClick={checkChannel} className="px-3 py-2 rounded bg-slate-800 hover:bg-slate-700">{t.configForm.check}</button>
            </div>
            {channel && <div className={`text-sm mt-1 ${channel.ok ? 'text-emerald-400' : 'text-amber-400'}`}>{channel.ok ? t.configForm.channelOk(channel.title || channel.chatId || '—', channel.canPost) : channel.error}</div>}
          </div>
          <div className="md:col-span-2">
            <label className="block text-sm text-slate-400 mb-1">{t.configForm.tagsQuery}</label>
            <input value={form.tagsQuery} onChange={e => setField('tagsQuery', e.target.value)} className="w-full px-3 py-2 rounded bg-slate-950 border border-slate-700" placeholder={t.configForm.tagsPlaceholder} />
          </div>
        </div>
      </section>

      <section className="bg-slate-900 border border-slate-800 rounded-lg p-4 space-y-4">
        <h2 className="font-semibold">{t.configForm.providersRatings}</h2>
        <div className="space-y-2">
          {form.providers.map((p, i) => (
            <div key={i} className="flex flex-wrap items-center gap-2">
              <select value={p.providerKey} onChange={e => updateProvider(i, { providerKey: e.target.value })} className="px-3 py-2 rounded bg-slate-950 border border-slate-700">
                {(providerOptions.length ? providerOptions : DEFAULT_PROVIDERS).map(k => <option key={k} value={k}>{k}</option>)}
              </select>
              <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={p.enabled} onChange={e => updateProvider(i, { enabled: e.target.checked })} /> {t.configForm.enabled}</label>
              <button type="button" onClick={() => moveProvider(i, -1)} className="px-2 py-1 rounded bg-slate-800">↑</button>
              <button type="button" onClick={() => moveProvider(i, 1)} className="px-2 py-1 rounded bg-slate-800">↓</button>
              <button type="button" onClick={() => removeProvider(i)} className="px-2 py-1 rounded bg-red-900/40 text-red-200">{t.configForm.remove}</button>
            </div>
          ))}
          <button type="button" onClick={addProvider} className="px-3 py-2 rounded bg-slate-800 hover:bg-slate-700">{t.configForm.addProvider}</button>
        </div>
        <div className="grid md:grid-cols-3 gap-4">
          <div>
            <label className="block text-sm text-slate-400 mb-1">{t.configForm.strategy}</label>
            <select value={form.providerStrategy} onChange={e => setField('providerStrategy', e.target.value)} className="w-full px-3 py-2 rounded bg-slate-950 border border-slate-700">
              <option value="Single">{t.configForm.strategyLabels.Single}</option>
              <option value="PriorityFailover">{t.configForm.strategyLabels.PriorityFailover}</option>
            </select>
          </div>
          <div>
            <label className="block text-sm text-slate-400 mb-1">{t.configForm.unknownRatingPolicy}</label>
            <select value={form.unknownRatingPolicy} onChange={e => setField('unknownRatingPolicy', e.target.value)} className="w-full px-3 py-2 rounded bg-slate-950 border border-slate-700">
              <option value="Reject">{t.configForm.policyLabels.Reject}</option>
              <option value="Allow">{t.configForm.policyLabels.Allow}</option>
            </select>
          </div>
          <div>
            <label className="block text-sm text-slate-400 mb-1">{t.configForm.maxQueueSize}</label>
            <input type="number" value={form.maxQueueSize} onChange={e => setField('maxQueueSize', Number(e.target.value))} className="w-full px-3 py-2 rounded bg-slate-950 border border-slate-700" />
          </div>
        </div>
        <div>
          <label className="block text-sm text-slate-400 mb-1">{t.configForm.allowedRatings}</label>
          <div className="flex flex-wrap gap-3">
            {ALL_RATINGS.map(r => (
              <label key={r} className="flex items-center gap-2 text-sm"><input type="checkbox" checked={form.allowedRatings.includes(r)} onChange={() => toggleRating(r)} /> {ratingLabel(r)}</label>
            ))}
          </div>
        </div>
      </section>

      <section className="bg-slate-900 border border-slate-800 rounded-lg p-4 space-y-4">
        <h2 className="font-semibold">{t.configForm.schedule}</h2>
        <div className="grid md:grid-cols-2 gap-4">
          <div>
            <label className="block text-sm text-slate-400 mb-1">{t.configForm.cronLabel}</label>
            <div className="flex gap-2">
              <input value={form.cronExpression} onChange={e => setField('cronExpression', e.target.value)} className="flex-1 px-3 py-2 rounded bg-slate-950 border border-slate-700 font-mono text-sm" />
              <button type="button" onClick={previewCron} className="px-3 py-2 rounded bg-slate-800 hover:bg-slate-700">{t.configForm.preview}</button>
            </div>
            {cronPreview.length > 0 && (
              <div className="mt-2">
                <div className="text-xs text-slate-500">{t.configForm.previewTimeZone}: {form.timeZoneId}</div>
                <ul className="text-xs text-slate-400 mt-1 space-y-1">{cronPreview.map((x, i) => <li key={i}>{formatDateInTimeZone(x, form.timeZoneId)}</li>)}</ul>
              </div>
            )}
          </div>
          <div>
            <label className="block text-sm text-slate-400 mb-1">{t.configForm.timeZone}</label>
            <input list="tz-list" value={form.timeZoneId} onChange={e => setField('timeZoneId', e.target.value)} className="w-full px-3 py-2 rounded bg-slate-950 border border-slate-700" />
            <datalist id="tz-list">{tzOptions.slice(0, 500).map(tz => <option key={tz} value={tz} />)}</datalist>
          </div>
        </div>
        <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={form.enabled} onChange={e => setField('enabled', e.target.checked)} /> {t.configForm.enabledLabel}</label>
      </section>

      <section className="bg-slate-900 border border-slate-800 rounded-lg p-4 space-y-4">
        <div className="flex items-center justify-between">
          <h2 className="font-semibold">{t.configForm.searchTest}</h2>
          <button type="button" onClick={testSearch} className="px-3 py-2 rounded bg-slate-800 hover:bg-slate-700">{t.configForm.runTestSearch}</button>
        </div>
        {searchResult && (
          <div className="space-y-2">
            <div className={`text-sm ${searchResult.ok ? 'text-emerald-400' : 'text-amber-400'}`}>{searchResult.ok ? t.configForm.foundResults(searchResult.results.length, searchResult.usedProvider || '—') : searchResult.error}</div>
            <div className="grid grid-cols-2 md:grid-cols-4 gap-3">
              {searchResult.results.map((r, i) => (
                <a key={i} href={r.fileUrl || '#'} target="_blank" className="bg-slate-950 border border-slate-800 rounded overflow-hidden block">
                  {r.previewUrl ? <img src={r.previewUrl} alt="" className="w-full h-32 object-cover" /> : <div className="w-full h-32 flex items-center justify-center text-slate-500 text-xs">{t.configForm.noPreview}</div>}
                  <div className="p-2 text-xs text-slate-400 truncate">{r.providerKey} #{r.externalPostId} · {ratingLabel(r.rating)}</div>
                </a>
              ))}
            </div>
          </div>
        )}
      </section>

      <div className="flex gap-3">
        <button disabled={save.isPending} onClick={() => { setError(null); save.mutate() }} className="px-4 py-2 rounded bg-indigo-600 hover:bg-indigo-500 disabled:opacity-50">{save.isPending ? t.configForm.saving : t.configForm.save}</button>
        <button onClick={() => nav('/configs')} className="px-4 py-2 rounded bg-slate-800 hover:bg-slate-700">{t.configForm.cancel}</button>
      </div>
    </div>
  )
}
