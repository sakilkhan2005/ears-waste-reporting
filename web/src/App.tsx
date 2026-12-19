import { useQuery, useQueryClient } from '@tanstack/react-query'
import { NavLink, Route, Routes } from 'react-router-dom'
import { api } from './api/client'
import { authMode, currentDevUser, devUsers, setDevUser, signOut } from './auth/session'
import { ErrorBox } from './components/ui'
import InvoicePage from './pages/InvoicePage'
import InvoicesPage from './pages/InvoicesPage'
import MonthlyClosePage from './pages/MonthlyClosePage'
import ReportPage from './pages/ReportPage'
import ReviewQueuePage from './pages/ReviewQueuePage'
import RulesPage from './pages/RulesPage'
import UploadPage from './pages/UploadPage'

export default function App() {
  const queryClient = useQueryClient()
  const me = useQuery({ queryKey: ['me'], queryFn: api.me })
  const queue = useQuery({ queryKey: ['review-queue'], queryFn: api.reviewQueue, enabled: me.data?.canReview === true })

  function switchUser(user: string) {
    setDevUser(user)
    queryClient.clear()
    me.refetch()
  }

  return (
    <div className="shell">
      <header className="topbar">
        <div className="brand">
          <span className="logo">EARS</span>
          <span className="brand-sub">Environmental Activity Reporting</span>
        </div>
        <nav>
          {me.data?.canUpload && <NavLink to="/upload">Upload</NavLink>}
          <NavLink to="/" end>Invoices</NavLink>
          {me.data?.canReview && (
            <NavLink to="/review">
              Review queue{queue.data && queue.data.length > 0 && <span className="count">{queue.data.length}</span>}
            </NavLink>
          )}
          <NavLink to="/report">Waste report</NavLink>
          <NavLink to="/close">Monthly close</NavLink>
          <NavLink to="/rules">Rules</NavLink>
        </nav>
        <div className="who">
          {authMode() === 'Development' ? (
            <label>
              <span className="muted">Signed in as (dev)</span>
              <select value={currentDevUser().user} onChange={e => switchUser(e.target.value)} aria-label="Signed in as">
                {devUsers.map(u => <option key={u.user} value={u.user}>{u.label}</option>)}
              </select>
            </label>
          ) : (
            <span>
              {me.data?.user}{' '}
              <button className="button link" onClick={() => signOut()}>Sign out</button>
            </span>
          )}
          {me.data && (
            <span className="muted small">
              {me.data.allCompanies ? 'All companies' : me.data.companies.join(', ') || 'No company access – ask for an EARS role'}
            </span>
          )}
        </div>
      </header>
      <main>
        {me.error ? <ErrorBox error={me.error} title="Cannot reach the EARS API" /> : (
          <Routes>
            <Route path="/" element={<InvoicesPage />} />
            <Route path="/upload" element={<UploadPage />} />
            <Route path="/review" element={<ReviewQueuePage />} />
            <Route path="/invoices/:id" element={<InvoicePage />} />
            <Route path="/report" element={<ReportPage />} />
            <Route path="/rules" element={<RulesPage />} />
            <Route path="/close" element={<MonthlyClosePage />} />
            <Route path="*" element={<p>Page not found.</p>} />
          </Routes>
        )}
      </main>
      <footer className="muted small">EARS · {authMode() === 'Development' ? 'development sign-in, test data' : 'signed in with Microsoft'} · approval here is for environmental reporting only, not payment</footer>
    </div>
  )
}
