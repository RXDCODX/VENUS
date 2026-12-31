import { useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { useAuth } from '../../auth/AuthContext'
import { useI18n } from '../../i18n/I18nContext'
import LocaleSwitcher from '../../i18n/LocaleSwitcher'

export default function LoginPage() {
  const { login } = useAuth()
  const { t } = useI18n()
  const nav = useNavigate()
  const [sp] = useSearchParams()
  const [username, setUsername] = useState('admin')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(false)

  const onSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    setError(null)
    setLoading(true)
    try {
      await login(username, password)
      nav(sp.get('returnUrl') || '/', { replace: true })
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.response?.data?.title || t.login.failed)
    } finally {
      setLoading(false)
    }
  }

  return (
    <div className="min-h-screen flex items-center justify-center bg-slate-950">
      <form onSubmit={onSubmit} className="w-full max-w-sm bg-slate-900 border border-slate-800 rounded-lg p-6 space-y-4">
        <div className="flex items-center justify-between">
          <h1 className="text-xl font-semibold">{t.login.title}</h1>
          <LocaleSwitcher />
        </div>
        {error && <div className="text-sm text-red-400 bg-red-950/40 border border-red-900 rounded p-2">{error}</div>}
        <div>
          <label className="block text-sm text-slate-400 mb-1">{t.login.username}</label>
          <input value={username} onChange={e => setUsername(e.target.value)} className="w-full px-3 py-2 rounded bg-slate-950 border border-slate-700 focus:outline-none focus:border-indigo-500" />
        </div>
        <div>
          <label className="block text-sm text-slate-400 mb-1">{t.login.password}</label>
          <input type="password" value={password} onChange={e => setPassword(e.target.value)} className="w-full px-3 py-2 rounded bg-slate-950 border border-slate-700 focus:outline-none focus:border-indigo-500" />
        </div>
        <button disabled={loading} className="w-full px-3 py-2 rounded bg-indigo-600 hover:bg-indigo-500 disabled:opacity-50">
          {loading ? t.login.signingIn : t.login.submit}
        </button>
      </form>
    </div>
  )
}
