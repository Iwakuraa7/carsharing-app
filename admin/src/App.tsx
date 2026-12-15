import { lazy, Suspense } from 'react'
import { Navigate, NavLink, Route, Routes } from 'react-router-dom'

import { signOut } from './api/endpoints'
import { useSession } from './auth/session'
import { formatPhone } from './format'
import { LoginPage } from './pages/LoginPage'
import { PaymentsPage } from './pages/PaymentsPage'
import { RentalsPage } from './pages/RentalsPage'
import { UserDetailPage } from './pages/UserDetailPage'
import { UsersPage } from './pages/UsersPage'

// The map library is large; load it only when the Fleet page is opened.
const FleetPage = lazy(() => import('./pages/FleetPage').then((m) => ({ default: m.FleetPage })))

export default function App() {
  const session = useSession()

  if (!session) return <LoginPage />

  if (session.user.role !== 'Admin') {
    return (
      <main className="centered">
        <div className="card narrow stack">
          <h1>No access</h1>
          <p className="muted">
            {formatPhone(session.user.phoneNumber)} is not an operator account. Add it to
            <code> Admin:PhoneNumbers</code> in the backend settings and sign in again.
          </p>
          <button className="btn" onClick={signOut}>
            Sign out
          </button>
        </div>
      </main>
    )
  }

  return (
    <div className="layout">
      <header className="topbar">
        <span className="brand">Carsharing · Operator</span>
        <nav>
          <NavLink to="/fleet">Fleet</NavLink>
          <NavLink to="/rentals">Rentals</NavLink>
          <NavLink to="/payments">Payments</NavLink>
          <NavLink to="/users">Verification</NavLink>
        </nav>
        <span className="spacer" />
        <span className="muted small">{formatPhone(session.user.phoneNumber)}</span>
        <button className="btn ghost" onClick={signOut}>
          Sign out
        </button>
      </header>
      <main className="content">
        <Routes>
          <Route
            path="/fleet"
            element={
              <Suspense fallback={<p className="muted">Loading map…</p>}>
                <FleetPage />
              </Suspense>
            }
          />
          <Route path="/rentals" element={<RentalsPage />} />
          <Route path="/payments" element={<PaymentsPage />} />
          <Route path="/users" element={<UsersPage />} />
          <Route path="/users/:id" element={<UserDetailPage />} />
          <Route path="*" element={<Navigate to="/fleet" replace />} />
        </Routes>
      </main>
    </div>
  )
}
