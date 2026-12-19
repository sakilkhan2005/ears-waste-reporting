import { useMutation, useQuery } from '@tanstack/react-query'
import { Fragment } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api } from '../api/client'
import type { WasteReportRow } from '../api/types'
import { downloadBlob, kg, month, companyName } from '../format'
import { Empty, ErrorBox, Loading } from '../components/ui'

export default function ReportPage() {
  const [params, setParams] = useSearchParams()
  const filter = { from: params.get('from') ?? '', to: params.get('to') ?? '', company: params.get('company') ?? '' }
  const companies = useQuery({ queryKey: ['companies'], queryFn: api.companies })
  const report = useQuery({ queryKey: ['waste-report', filter], queryFn: () => api.wasteReport(filter) })
  const csv = useMutation({
    mutationFn: () => api.wasteReportCsv(filter),
    onSuccess: blob => downloadBlob(blob, `waste-kg-${filter.from || 'all'}-${filter.to || 'all'}${filter.company ? '-' + filter.company : ''}.csv`),
  })

  function set(key: string, value: string) {
    const next = new URLSearchParams(params)
    if (value) next.set(key, value)
    else next.delete(key)
    setParams(next)
  }

  const r = report.data
  const groups = r ? groupBy(r.rows, row => row.companyCode ?? '') : []

  return (
    <section>
      <h1>Waste report (kg)</h1>
      <div className="filters">
        <label>From <input type="month" value={filter.from} onChange={e => set('from', e.target.value)} aria-label="From month" /></label>
        <label>To <input type="month" value={filter.to} onChange={e => set('to', e.target.value)} aria-label="To month" /></label>
        <label>
          Company
          <select value={filter.company} onChange={e => set('company', e.target.value)}>
            <option value="">All I can see</option>
            {companies.data?.map(c => <option key={c.code} value={c.code}>{companyName(c.code)}</option>)}
          </select>
        </label>
        <button className="button secondary" disabled={!r || csv.isPending} onClick={() => csv.mutate()}>Download CSV</button>
      </div>
      {csv.error && <ErrorBox error={csv.error} title="Download failed" />}

      {report.isLoading ? <Loading /> : report.error ? <ErrorBox error={report.error} /> : r && (
        <>
          {r.rulesDraft && (
            <div className="alert alert-warn">
              <strong>DRAFT rules ({r.rulesVersion}).</strong> Bin weights and waste streams have not been approved by the Business yet,
              so these numbers are not final. <Link to="/rules">See the rules</Link>
            </div>
          )}
          <p className="summary">
            <strong>{kg(r.totalKg)}</strong> from Ready and Approved invoices
            {r.pendingReviewInvoices > 0 && (
              <> · <Link to="/review">{r.pendingReviewInvoices} invoice{r.pendingReviewInvoices > 1 ? 's' : ''} still in review</Link>
                {' '}({kg(r.pendingReviewKg)} so far{r.uncalculatedActivities > 0 && `, ${r.uncalculatedActivities} lines not yet calculable`}) – not included</>
            )}
          </p>
          {r.rows.length === 0 ? <Empty>No waste activities for this selection.</Empty> : (
            <table className="grid">
              <thead>
                <tr>
                  <th>Company</th><th>Month</th><th>Waste stream</th><th>Treatment</th>
                  <th className="num">kg</th><th className="num">of which estimated</th><th className="num">Lines</th><th className="num">Invoices</th>
                </tr>
              </thead>
              <tbody>
                {groups.map(([code, rows]) => (
                  <Fragment key={code}>
                    {rows.map((row, n) => (
                      <tr key={n}>
                        <td>{n === 0 ? companyName(code || null) : ''}</td>
                        <td>{month(row.period)}</td>
                        <td>{row.wasteStream ?? <span className="error-text">Unknown</span>}</td>
                        <td>{row.treatment}</td>
                        <td className="num">
                          {kg(row.quantityKg)}
                          {row.uncalculatedActivities > 0 && (
                            <div className="error-text small" title="Approved by a reviewer although kg could not be calculated">
                              {row.uncalculatedActivities} line{row.uncalculatedActivities > 1 ? 's' : ''} without kg
                            </div>
                          )}
                        </td>
                        <td className="num muted">{row.estimatedKg ? kg(row.estimatedKg) : ''}</td>
                        <td className="num">{row.activities}</td>
                        <td className="num">{row.invoices}</td>
                      </tr>
                    ))}
                    <tr className="subtotal">
                      <td colSpan={4}>{companyName(code || null)} total</td>
                      <td className="num">{kg(sum(rows, x => x.quantityKg))}</td>
                      <td className="num">{kg(sum(rows, x => x.estimatedKg))}</td>
                      <td colSpan={2}></td>
                    </tr>
                  </Fragment>
                ))}
              </tbody>
              <tfoot>
                <tr><td colSpan={4}>Total</td><td className="num">{kg(r.totalKg)}</td><td className="num">{kg(sum(r.rows, x => x.estimatedKg))}</td><td colSpan={2}></td></tr>
              </tfoot>
            </table>
          )}
          <p className="muted small">Rules {r.rulesVersion}. Month is the service date, or the invoice date when a line has none. Rejected invoices are left out.</p>
        </>
      )}
    </section>
  )
}

const sum = (rows: WasteReportRow[], f: (r: WasteReportRow) => number) => rows.reduce((s, r) => s + f(r), 0)

function groupBy<T>(items: T[], key: (t: T) => string): [string, T[]][] {
  const map = new Map<string, T[]>()
  for (const item of items) map.set(key(item), [...(map.get(key(item)) ?? []), item])
  return [...map.entries()]
}
