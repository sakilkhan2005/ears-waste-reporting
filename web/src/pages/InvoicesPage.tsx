import { useQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router-dom'
import { api } from '../api/client'
import InvoiceTable from '../components/InvoiceTable'
import { ErrorBox, Loading } from '../components/ui'
import { companyName } from '../format'

const statuses = ['', 'Ready', 'NeedsReview', 'Approved', 'Rejected']

export default function InvoicesPage() {
  const [params, setParams] = useSearchParams()
  const status = params.get('status') ?? ''
  const company = params.get('company') ?? ''
  const companies = useQuery({ queryKey: ['companies'], queryFn: api.companies })
  const invoices = useQuery({ queryKey: ['invoices', status, company], queryFn: () => api.invoices(status, company) })

  function set(key: string, value: string) {
    const next = new URLSearchParams(params)
    if (value) next.set(key, value)
    else next.delete(key)
    setParams(next)
  }

  return (
    <section>
      <h1>Invoices</h1>
      <div className="filters">
        <label>
          Status
          <select value={status} onChange={e => set('status', e.target.value)}>
            {statuses.map(s => <option key={s} value={s}>{s === '' ? 'All' : s === 'NeedsReview' ? 'Needs review' : s}</option>)}
          </select>
        </label>
        <label>
          Company
          <select value={company} onChange={e => set('company', e.target.value)}>
            <option value="">All I can see</option>
            {companies.data?.map(c => <option key={c.code} value={c.code}>{companyName(c.code)}</option>)}
          </select>
        </label>
        {invoices.data && <span className="muted">{invoices.data.length} invoices</span>}
      </div>
      {invoices.isLoading ? <Loading /> : invoices.error ? <ErrorBox error={invoices.error} /> : <InvoiceTable invoices={invoices.data ?? []} />}
    </section>
  )
}
