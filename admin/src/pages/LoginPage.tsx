import { useState, type FormEvent } from 'react'

import { errorMessage } from '../api/client'
import { requestOtp, verifyOtp } from '../api/endpoints'

export function LoginPage() {
  const [phone, setPhone] = useState('')
  const [normalizedPhone, setNormalizedPhone] = useState<string | null>(null)
  const [code, setCode] = useState('')
  const [devCode, setDevCode] = useState<string | null>(null)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function handlePhone(e: FormEvent) {
    e.preventDefault()
    setLoading(true)
    setError(null)
    try {
      const response = await requestOtp(phone)
      setNormalizedPhone(response.phoneNumber)
      setDevCode(response.devCode)
    } catch (err) {
      setError(errorMessage(err))
    } finally {
      setLoading(false)
    }
  }

  async function handleCode(e: FormEvent) {
    e.preventDefault()
    if (!normalizedPhone) return
    setLoading(true)
    setError(null)
    try {
      await verifyOtp(normalizedPhone, code) // the session store re-renders App on success
    } catch (err) {
      setError(errorMessage(err))
      setLoading(false)
    }
  }

  return (
    <main className="centered">
      <div className="card narrow stack">
        <div>
          <h1>Operator sign-in</h1>
          <p className="muted">Carsharing back office</p>
        </div>

        {!normalizedPhone ? (
          <form className="stack" onSubmit={handlePhone}>
            <label className="field">
              <span>Phone number</span>
              <input
                value={phone}
                onChange={(e) => setPhone(e.target.value)}
                placeholder="+996 700 000 001"
                inputMode="tel"
                autoComplete="tel"
                autoFocus
                required
              />
            </label>
            <button className="btn primary" disabled={loading || !phone.trim()}>
              {loading ? 'Sending…' : 'Get code'}
            </button>
          </form>
        ) : (
          <form className="stack" onSubmit={handleCode}>
            <label className="field">
              <span>Code sent to {normalizedPhone}</span>
              <input
                value={code}
                onChange={(e) => setCode(e.target.value.replace(/\D/g, '').slice(0, 6))}
                inputMode="numeric"
                autoComplete="one-time-code"
                autoFocus
                required
              />
            </label>
            {devCode && (
              <p className="notice">
                Development mode: your code is <strong>{devCode}</strong>{' '}
                <button type="button" className="link" onClick={() => setCode(devCode)}>
                  Fill in
                </button>
              </p>
            )}
            <button className="btn primary" disabled={loading || code.length !== 6}>
              {loading ? 'Checking…' : 'Sign in'}
            </button>
            <button
              type="button"
              className="btn ghost"
              onClick={() => {
                setNormalizedPhone(null)
                setCode('')
                setError(null)
              }}>
              Use another number
            </button>
          </form>
        )}

        {error && (
          <p className="notice danger" role="alert">
            {error}
          </p>
        )}
      </div>
    </main>
  )
}
