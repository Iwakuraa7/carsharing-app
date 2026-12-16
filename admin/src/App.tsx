import { lazy, Suspense } from 'react'
import { Navigate, NavLink, Route, Routes } from 'react-router-dom'

import { signOut } from './api/endpoints'
import { useLive, useLiveUpdates } from './api/live'
import { useSession } from './auth/session'
import { formatPhone } from './format'
import { CustomersPage } from './pages/CustomersPage'
import { DamageDetailPage } from './pages/DamageDetailPage'
import { DamagePage } from './pages/DamagePage'
import { FinesPage } from './pages/FinesPage'
import { LoginPage } from './pages/LoginPage'
import { PaymentsPage } from './pages/PaymentsPage'
import { RentalDetailPage } from './pages/RentalDetailPage'
import { RentalsPage } from './pages/RentalsPage'
import { ReportsPage } from './pages/ReportsPage'
import { UserDetailPage } from './pages/UserDetailPage'
import { UsersPage } from './pages/UsersPage'

// The map library is large; load it only when the Fleet page is opened.
const FleetPage = lazy(() => import('./pages/FleetPage').then((m) => ({ default: m.FleetPage })))

export default function App() {
  const session = useSession()
  useLiveUpdates(session?.user.role === 'Admin')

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
          <NavLink to="/customers">Customers</NavLink>
          <NavLink to="/damage">Damage</NavLink>
          <NavLink to="/fines">Fines</NavLink>
          <NavLink to="/payments">Payments</NavLink>
          <NavLink to="/reports">Reports</NavLink>
          <NavLink to="/users">Verification</NavLink>
        </nav>
        <span className="spacer" />
        <LiveBadge />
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
          <Route path="/rentals/:id" element={<RentalDetailPage />} />
          <Route path="/customers" element={<CustomersPage />} />
          <Route path="/reports" element={<ReportsPage />} />
          <Route path="/damage" element={<DamagePage />} />
          <Route path="/damage/:id" element={<DamageDetailPage />} />
          <Route path="/fines" element={<FinesPage />} />
          <Route path="/payments" element={<PaymentsPage />} />
          <Route path="/users" element={<UsersPage />} />
          <Route path="/users/:id" element={<UserDetailPage />} />
          <Route path="*" element={<Navigate to="/fleet" replace />} />
        </Routes>
      </main>
    </div>
  )
}

/** Shows whether changes stream in by themselves (green) or the panel is falling back to polling. */
function LiveBadge() {
  const live = useLive()
  return (
    <span className={`live-badge ${live ? 'on' : 'off'}`} title={live ? 'Changes appear as they happen' : 'Reconnecting… pages refresh every few seconds meanwhile'}>
      <span className="dot" />
      {live ? 'Live' : 'Offline'}
    </span>
  )
}
