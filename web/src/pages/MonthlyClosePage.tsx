import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Fragment, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api } from '../api/client'
import type { PeriodSummary } from '../api/types'
import { ErrorBox, Empty, Loading } from '../components/ui'
import { bytes, companyName, dateTime, downloadBlob, kg, month } from '../format'

type Pending = { key: string; kind: 'close' | 'reopen' } | null

export default function MonthlyClosePage() {
  const queryClient = useQueryClient()
  const [params, setParams] = useSearchParams()
  const company = params.get('company') ?? ''
  const me = useQuery({ queryKey: ['me'], queryFn: api.me })
  const companies = useQuery({ queryKey: ['companies'], queryFn: api.companies })
  const periods = useQuery({ queryKey: ['periods', company], queryFn: () => api.periods(company) })
  const [open, setOpen] = useState<string | null>(null)
  const [pending, setPending] = useState<Pending>(null)
  const [text, setText] = useState('')
  const [groupMonth, setGroupMonth] = useState('')

  const download = useMutation({
    mutationFn: (get: () => Promise<{ blob: Blob; name: string }>) => get(),
    onSuccess: f => downloadBlob(f.blob, f.name),
  })
  const action = useMutation({
    mutationFn: (p: PeriodSummary) =>
      pending?.kind === 'reopen' ? api.reopenPeriod(p.companyCode, p.period, text) : api.closePeriod(p.companyCode, p.period, text),
    onSuccess: (_, p) => {
      setPending(null)
      setText('')
      setOpen(key(p))
      queryClient.invalidateQueries({ queryKey: ['periods'] })
      queryClient.invalidateQueries({ queryKey: ['snapshots', p.companyCode, p.period] })
    },
  })

  const canClose = me.data?.canApproveReports === true
  const key = (p: PeriodSummary) => `${p.companyCode}/${p.period}`

  return (
    <section>
      <h1>Monthly close</h1>
      <p className="muted">
        Each company closes its own month. Closing issues the Excel report from <strong>approved</strong> invoices only and keeps an
        unchangeable copy. A late invoice or correction needs the month reopened with a reason; closing again issues the next version.
      </p>
      <div className="filters">
        <label>
          Company
          <select value={company} onChange={e => setParams(e.target.value ? { company: e.target.value } : {})}>
            <option value="">All I can see</option>
            {companies.data?.map(c => <option key={c.code} value={c.code}>{companyName(c.code)}</option>)}
          </select>
        </label>
        {me.data?.allCompanies && (
          <>
            <label>Group workbook <input type="month" value={groupMonth} onChange={e => setGroupMonth(e.target.value)} aria-label="Group month" /></label>
            <button className="button secondary" disabled={!groupMonth || download.isPending} onClick={() => download.mutate(() => api.groupWorkbook(groupMonth))}>
              Download group workbook
            </button>
          </>
        )}
      </div>
      {download.error && <ErrorBox error={download.error} title="Download failed" />}

      {periods.isLoading ? <Loading /> : periods.error ? <ErrorBox error={periods.error} /> : !periods.data?.length ? (
        <Empty>No months with waste activities yet. Upload invoices first.</Empty>
      ) : (
        <table className="grid">
          <thead>
            <tr>
              <th>Month</th><th>Company</th><th>Status</th><th className="num">Approved invoices</th><th className="num">Waiting</th>
              <th className="num">Approved kg</th><th className="num">kg not yet approved</th><th>Report</th><th></th>
            </tr>
          </thead>
          <tbody>
            {periods.data.map(p => (
              <Fragment key={key(p)}>
                <tr>
                  <td className="nowrap">{month(p.period)}</td>
                  <td>{companyName(p.companyCode)}</td>
                  <td>
                    <span className={`badge badge-${p.status.toLowerCase()}`}>{p.status}{p.version > 0 && ` v${p.version}`}</span>
                    {p.status === 'Closed' && <div className="muted small">{p.closedBy}, {dateTime(p.closedAt)}</div>}
                    {p.reopenReason && <div className="muted small">Reopened: {p.reopenReason}</div>}
                  </td>
                  <td className="num">{p.invoicesApproved}</td>
                  <td className="num">
                    {p.blockers > 0 ? <Link to="/review">{p.blockers}</Link> : 0}
                    {p.invoicesRejected > 0 && <div className="muted small">{p.invoicesRejected} rejected</div>}
                  </td>
                  <td className="num">{kg(p.approvedKg)}</td>
                  <td className="num muted">{p.pendingKg ? kg(p.pendingKg) : ''}</td>
                  <td>
                    <button className="button link" onClick={() => download.mutate(() => api.workbook(p.companyCode, p.period))}>
                      {p.status === 'Closed' ? `Download v${p.version}` : 'Download draft'}
                    </button>
                    {p.version > 0 && (
                      <button className="button link" onClick={() => setOpen(open === key(p) ? null : key(p))}>
                        {open === key(p) ? 'Hide versions' : 'Versions'}
                      </button>
                    )}
                  </td>
                  <td className="nowrap">
                    {canClose && p.status !== 'Closed' && (
                      <button className="button" disabled={p.blockers > 0}
                        title={p.blockers > 0 ? 'Approve or reject every invoice in this month first' : 'Issue the report and lock the month'}
                        onClick={() => { setPending({ key: key(p), kind: 'close' }); setText('') }}>
                        Close month
                      </button>
                    )}
                    {canClose && p.status === 'Closed' && (
                      <button className="button secondary" onClick={() => { setPending({ key: key(p), kind: 'reopen' }); setText('') }}>Reopen…</button>
                    )}
                  </td>
                </tr>
                {pending?.key === key(p) && (
                  <tr className="inline-form">
                    <td colSpan={9}>
                      <div className="row">
                        <label className="stack grow">
                          <span>{pending.kind === 'close'
                            ? `Close ${month(p.period)} for ${companyName(p.companyCode)}: issues version ${p.version + 1} with ${kg(p.approvedKg)}. Note (optional)`
                            : `Reopen ${month(p.period)} for ${companyName(p.companyCode)}. Version ${p.version} stays on record. Reason (required)`}</span>
                          <input autoFocus value={text} onChange={e => setText(e.target.value)}
                            placeholder={pending.kind === 'close' ? 'e.g. Signed off by sustainability team' : 'e.g. Late invoice from Harbourside'} />
                        </label>
                        <button className={pending.kind === 'close' ? 'button' : 'button danger'}
                          disabled={action.isPending || (pending.kind === 'reopen' && !text.trim())} onClick={() => action.mutate(p)}>
                          {pending.kind === 'close' ? 'Confirm close' : 'Confirm reopen'}
                        </button>
                        <button className="button link" onClick={() => setPending(null)}>Cancel</button>
                      </div>
                      {action.error && <ErrorBox error={action.error} />}
                    </td>
                  </tr>
                )}
                {open === key(p) && <Versions company={p.companyCode} period={p.period} onDownload={id => download.mutate(() => api.snapshotFile(id))} />}
              </Fragment>
            ))}
          </tbody>
        </table>
      )}
    </section>
  )
}

function Versions({ company, period, onDownload }: { company: string; period: string; onDownload: (id: string) => void }) {
  const snapshots = useQuery({ queryKey: ['snapshots', company, period], queryFn: () => api.snapshots(company, period) })
  return (
    <tr className="versions">
      <td colSpan={9}>
        {snapshots.isLoading ? <Loading /> : snapshots.error ? <ErrorBox error={snapshots.error} /> : (
          <table className="grid compact">
            <thead><tr><th>Version</th><th>Issued</th><th>By</th><th className="num">kg</th><th className="num">Lines</th><th>Rules</th><th>SHA-256</th><th>Note</th><th></th></tr></thead>
            <tbody>
              {snapshots.data?.map(s => (
                <tr key={s.id}>
                  <td>v{s.version}</td>
                  <td className="nowrap">{dateTime(s.createdAt)}</td>
                  <td className="small">{s.createdBy}</td>
                  <td className="num">{kg(s.totalKg)}</td>
                  <td className="num">{s.activityCount}</td>
                  <td className="small">{s.rulesVersion}{s.rulesDraft && <span className="tag">draft</span>}</td>
                  <td className="small mono" title={s.sha256}>{s.sha256.slice(0, 12)}…</td>
                  <td className="small">{s.note}</td>
                  <td><button className="button link" onClick={() => onDownload(s.id)}>{s.fileName}</button> <span className="muted small">{bytes(s.sizeBytes)}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </td>
    </tr>
  )
}
