import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { api } from '../api/client'
import type { Activity, Invoice } from '../api/types'
import { date, dateTime, kg, methodLabel, money, num, companyName } from '../format'
import { ErrorBox, Field, Loading, StatusBadge } from '../components/ui'

type Tab = 'lines' | 'details' | 'audit'

export default function InvoicePage() {
  const { id = '' } = useParams()
  const [tab, setTab] = useState<Tab>('lines')
  const [showPdf, setShowPdf] = useState(true)
  const invoice = useQuery({ queryKey: ['invoice', id], queryFn: () => api.invoice(id) })
  const activities = useQuery({ queryKey: ['activities', id], queryFn: () => api.activities(id) })

  if (invoice.isLoading) return <Loading what="Loading invoice" />
  if (invoice.error || !invoice.data) return <ErrorBox error={invoice.error ?? 'Not found'} />
  const inv = invoice.data
  const acts = activities.data ?? []
  const totalKg = acts.reduce((s, a) => s + (a.quantityKg ?? 0), 0)
  const estimateKg = acts.filter(a => a.isEstimate).reduce((s, a) => s + (a.quantityKg ?? 0), 0)

  return (
    <section>
      <p className="crumbs"><Link to="/">Invoices</Link> / {inv.vendorName ?? 'Unknown vendor'} {inv.invoiceNumber}</p>
      <div className="invoice-head">
        <div>
          <h1>{inv.vendorName ?? 'Unknown vendor'} <span className="muted">#{inv.invoiceNumber ?? '–'}</span></h1>
          <div className="head-facts">
            <StatusBadge status={inv.status} />
            <span>{companyName(inv.companyCode)}</span>
            <span>{date(inv.invoiceDate)}</span>
            <span>{money(inv.totalIncGst)} inc GST</span>
            <span><strong>{kg(totalKg)}</strong> reported{estimateKg > 0 && <span className="muted"> ({kg(estimateKg)} estimated)</span>}</span>
          </div>
        </div>
        <button className="button secondary" onClick={() => setShowPdf(!showPdf)}>{showPdf ? 'Hide PDF' : 'Show PDF'}</button>
      </div>

      {inv.reviewReasons.length > 0 && (
        <div className="alert alert-warn">
          <strong>Needs a person because:</strong>
          <ul>{inv.reviewReasons.map((r, n) => <li key={n}>{r}</li>)}</ul>
        </div>
      )}
      {inv.reviewedBy && (
        <div className="alert alert-info">
          {inv.status} by {inv.reviewedBy} on {dateTime(inv.reviewedAt)}{inv.reviewNote && <>: “{inv.reviewNote}”</>}
        </div>
      )}

      <ReviewActions invoice={inv} />

      <div className={`split ${showPdf ? '' : 'no-pdf'}`}>
        {showPdf && <PdfViewer documentId={inv.documentId} />}
        <div className="detail">
          <div className="tabs" role="tablist">
            <button role="tab" aria-selected={tab === 'lines'} onClick={() => setTab('lines')}>Lines and kg ({inv.lines.length})</button>
            <button role="tab" aria-selected={tab === 'details'} onClick={() => setTab('details')}>Invoice details</button>
            <button role="tab" aria-selected={tab === 'audit'} onClick={() => setTab('audit')}>Audit trail</button>
          </div>
          {tab === 'lines' && <LinesTable invoice={inv} activities={acts} />}
          {tab === 'details' && <Details invoice={inv} />}
          {tab === 'audit' && <Audit id={inv.id} />}
        </div>
      </div>
    </section>
  )
}

function PdfViewer({ documentId }: { documentId: string }) {
  const [url, setUrl] = useState<string | null>(null)
  const [error, setError] = useState<unknown>(null)
  useEffect(() => {
    let objectUrl: string | null = null
    let cancelled = false
    api.documentFile(documentId).then(blob => {
      if (cancelled) return
      objectUrl = URL.createObjectURL(blob)
      setUrl(objectUrl)
    }).catch(e => !cancelled && setError(e))
    return () => {
      cancelled = true
      if (objectUrl) URL.revokeObjectURL(objectUrl)
    }
  }, [documentId])
  if (error) return <div className="pdf"><ErrorBox error={error} title="Cannot show the PDF" /></div>
  if (!url) return <div className="pdf"><Loading what="Loading PDF" /></div>
  return <iframe className="pdf" src={url} title="Original invoice PDF" />
}

function LinesTable({ invoice, activities }: { invoice: Invoice; activities: Activity[] }) {
  const byLine = new Map(activities.map(a => [a.lineNo, a]))
  return (
    <div className="scroll">
      <table className="grid compact">
        <thead>
          <tr>
            <th>#</th><th>Date</th><th>Description</th><th className="num">Qty</th><th>Unit</th>
            <th className="num">Weight kg</th><th className="num">Ex GST</th><th className="num">kg reported</th><th>How</th><th>Waste stream</th>
          </tr>
        </thead>
        <tbody>
          {[...invoice.lines].sort((a, b) => a.lineNo - b.lineNo).map(l => {
            const a = byLine.get(l.lineNo)
            const excluded = !a
            return (
              <tr key={l.id} className={a?.problem ? 'problem' : excluded ? 'excluded' : ''}>
                <td className="muted">{l.lineNo}</td>
                <td className="nowrap">{l.serviceDate ? date(l.serviceDate) : ''}</td>
                <td>{l.description}{l.itemCode && <div className="muted small">{l.itemCode}</div>}</td>
                <td className="num">{num(l.quantity)}</td>
                <td>{[...new Set([l.uom, l.binSize].filter(Boolean))].join(' · ')}</td>
                <td className="num">{num(l.weightKg)}</td>
                <td className="num">{money(l.amountExGst)}</td>
                <td className="num strong">{a ? kg(a.quantityKg) : ''}</td>
                <td className="small">
                  {a ? (
                    <>
                      <span title={a.basis}>{methodLabel[a.method] ?? a.method}</span>
                      {a.isEstimate && <span className="tag">estimate</span>}
                      {a.isEstimate && <div className="muted">{a.basis}</div>}
                      {a.problem && <div className="error-text">{a.problem}</div>}
                    </>
                  ) : (
                    <span className="muted">{l.lineType === 'Service' ? 'Not reported (levy)' : `${l.lineType} – not an activity`}</span>
                  )}
                </td>
                <td className="small">{a?.wasteStream && <>{a.wasteStream}<div className="muted">{a.treatment}</div></>}</td>
              </tr>
            )
          })}
        </tbody>
      </table>
    </div>
  )
}

function Details({ invoice: i }: { invoice: Invoice }) {
  return (
    <div>
      <dl className="fields">
        <Field label="Vendor">{i.vendorName}</Field>
        <Field label="Vendor ABN">{i.vendorAbn}</Field>
        <Field label="Vendor account">{i.vendorAccountNumber}</Field>
        <Field label="Invoice number">{i.invoiceNumber}</Field>
        <Field label="Invoice date">{date(i.invoiceDate)}</Field>
        <Field label="Due date">{date(i.dueDate)}</Field>
        <Field label="PO number">{i.poNumber}</Field>
        <Field label="Bill to">{i.billToName}</Field>
        <Field label="Bill-to ABN">{i.billToAbn}</Field>
        <Field label="Site">{i.siteAddress}</Field>
        <Field label="Subtotal ex GST">{money(i.subtotalExGst)}</Field>
        <Field label="GST">{money(i.gst)}</Field>
        <Field label="Total inc GST">{money(i.totalIncGst)}</Field>
        <Field label="Company">{companyName(i.companyCode)}</Field>
        <Field label="How the company was found">{i.companyMatchMethod}{i.companyMatchReason && <div className="muted small">{i.companyMatchReason}</div>}</Field>
        <Field label="Read by">{i.engine}, {i.tier}{i.adapterKey && ` (${i.adapterKey})`}</Field>
        <Field label="Pages">{i.pageCount}</Field>
        <Field label="Extracted">{dateTime(i.extractedAt)}</Field>
      </dl>
      <h3>Checks</h3>
      {i.issues.length === 0 ? <p className="muted">All checks passed: lines add up to the subtotal, and subtotal + GST = total.</p> : (
        <ul className="issues">{i.issues.map((x, n) => <li key={n}>{x}</li>)}</ul>
      )}
    </div>
  )
}

function Audit({ id }: { id: string }) {
  const audit = useQuery({ queryKey: ['audit', id], queryFn: () => api.audit(id) })
  if (audit.isLoading) return <Loading />
  if (audit.error) return <ErrorBox error={audit.error} />
  return (
    <table className="grid compact">
      <thead><tr><th>When</th><th>Who</th><th>What</th><th>Details</th></tr></thead>
      <tbody>
        {audit.data?.map(e => (
          <tr key={e.id}><td className="nowrap">{dateTime(e.at)}</td><td className="small">{e.user}</td><td>{e.action}</td><td className="small">{e.details}</td></tr>
        ))}
      </tbody>
    </table>
  )
}

function ReviewActions({ invoice }: { invoice: Invoice }) {
  const queryClient = useQueryClient()
  const me = useQuery({ queryKey: ['me'], queryFn: api.me })
  const companies = useQuery({ queryKey: ['companies'], queryFn: api.companies })
  const [company, setCompany] = useState(invoice.companyCode ?? '')
  const [note, setNote] = useState('')
  const [rejecting, setRejecting] = useState(false)

  const action = useMutation({
    mutationFn: (run: () => Promise<unknown>) => run(),
    onSuccess: () => {
      setNote('')
      setRejecting(false)
      for (const key of [['invoice', invoice.id], ['activities', invoice.id], ['audit', invoice.id], ['invoices'], ['review-queue']])
        queryClient.invalidateQueries({ queryKey: key })
    },
  })

  if (!me.data?.canReview || invoice.status === 'Approved' || invoice.status === 'Rejected') return null
  const openReasons = invoice.reviewReasons.length > 0

  return (
    <div className="card actions">
      <div className="row">
        <label className="stack">
          <span>Company</span>
          <select value={company} onChange={e => setCompany(e.target.value)} aria-label="Assign company">
            <option value="">Not decided</option>
            {companies.data?.map(c => <option key={c.code} value={c.code}>{companyName(c.code)}</option>)}
          </select>
        </label>
        <button className="button secondary" disabled={!company || company === invoice.companyCode || action.isPending}
          onClick={() => action.mutate(() => api.assignCompany(invoice.id, company, note))}>
          Assign company
        </button>
        <label className="stack grow">
          <span>{rejecting ? 'Reason for rejecting (required)' : openReasons ? 'Note (required to approve with open reasons)' : 'Note (optional)'}</span>
          <input value={note} onChange={e => setNote(e.target.value)} placeholder={rejecting ? 'e.g. Not our invoice' : 'e.g. Bin weight confirmed with vendor'} />
        </label>
      </div>
      <div className="row">
        {rejecting ? (
          <>
            <button className="button danger" disabled={!note.trim() || action.isPending} onClick={() => action.mutate(() => api.reject(invoice.id, note))}>Reject invoice</button>
            <button className="button link" onClick={() => setRejecting(false)}>Cancel</button>
          </>
        ) : (
          <>
            <button className="button" disabled={!invoice.companyCode || (openReasons && !note.trim()) || action.isPending}
              onClick={() => action.mutate(() => api.approve(invoice.id, note))}>
              Approve
            </button>
            <button className="button secondary" disabled={action.isPending} onClick={() => setRejecting(true)}>Reject…</button>
            <button className="button secondary" disabled={action.isPending} onClick={() => action.mutate(() => api.recalculate(invoice.id))}
              title="Work out kg again with the current rules file">
              Recalculate kg
            </button>
          </>
        )}
        {!invoice.companyCode && <span className="muted small">Assign a company before approving.</span>}
      </div>
      {action.error && <ErrorBox error={action.error} />}
    </div>
  )
}
