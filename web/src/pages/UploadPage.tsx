import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type DragEvent } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api/client'
import type { UploadResponse } from '../api/types'
import { bytes, dateTime, companyName } from '../format'
import { Empty, ErrorBox, Loading, StatusBadge } from '../components/ui'

const maxBytes = 25 * 1024 * 1024

export default function UploadPage() {
  const queryClient = useQueryClient()
  const me = useQuery({ queryKey: ['me'], queryFn: api.me })
  const companies = useQuery({ queryKey: ['companies'], queryFn: api.companies })
  const documents = useQuery({
    queryKey: ['documents'],
    queryFn: api.documents,
    // keep refreshing while anything is still being extracted
    refetchInterval: q => (q.state.data?.some(d => d.status === 'Queued' || d.status === 'Processing') ? 2000 : false),
  })

  const [files, setFiles] = useState<File[]>([])
  const [company, setCompany] = useState('')
  const [dragging, setDragging] = useState(false)
  const [result, setResult] = useState<UploadResponse | null>(null)

  const singleCompany = me.data && !me.data.allCompanies && me.data.companies.length === 1 ? me.data.companies[0] : null
  const chosenCompany = singleCompany ?? company

  const upload = useMutation({
    mutationFn: () => api.upload(files, chosenCompany || undefined),
    onSuccess: r => {
      setResult(r)
      setFiles([])
      queryClient.invalidateQueries({ queryKey: ['documents'] })
      queryClient.invalidateQueries({ queryKey: ['invoices'] })
      queryClient.invalidateQueries({ queryKey: ['review-queue'] })
    },
  })

  function addFiles(list: FileList | null) {
    if (!list) return
    const pdfs = Array.from(list).filter(f => f.name.toLowerCase().endsWith('.pdf'))
    setFiles(prev => [...prev, ...pdfs.filter(p => !prev.some(f => f.name === p.name && f.size === p.size))])
    setResult(null)
  }

  function onDrop(e: DragEvent) {
    e.preventDefault()
    setDragging(false)
    addFiles(e.dataTransfer.files)
  }

  const tooBig = files.filter(f => f.size > maxBytes)
  const needsCompany = me.data && !me.data.allCompanies && !singleCompany && !company

  return (
    <section>
      <h1>Upload invoices</h1>
      <div className="card">
        <div className="row">
          <label className="stack">
            <span>Company</span>
            {singleCompany ? (
              <strong>{companyName(singleCompany)}</strong>
            ) : (
              <select value={company} onChange={e => setCompany(e.target.value)} aria-label="Company">
                <option value="">{me.data?.allCompanies ? 'Let EARS work it out from the invoice' : 'Choose a company'}</option>
                {companies.data?.map(c => <option key={c.code} value={c.code}>{companyName(c.code)} – {c.legalName}</option>)}
              </select>
            )}
          </label>
        </div>

        <div
          className={`dropzone ${dragging ? 'dragging' : ''}`}
          onDragOver={e => { e.preventDefault(); setDragging(true) }}
          onDragLeave={() => setDragging(false)}
          onDrop={onDrop}
        >
          <p>Drag PDF invoices here, or</p>
          <label className="button secondary">
            Choose files
            <input type="file" accept="application/pdf,.pdf" multiple hidden onChange={e => { addFiles(e.target.files); e.target.value = '' }} />
          </label>
          <p className="muted small">PDF only, up to 25 MB each. The same file twice is only processed once.</p>
        </div>

        {files.length > 0 && (
          <ul className="filelist">
            {files.map(f => (
              <li key={f.name + f.size}>
                <span>{f.name}</span>
                <span className={f.size > maxBytes ? 'error-text' : 'muted'}>{bytes(f.size)}</span>
                <button className="link" onClick={() => setFiles(files.filter(x => x !== f))}>Remove</button>
              </li>
            ))}
          </ul>
        )}
        {tooBig.length > 0 && <div className="alert alert-error">{tooBig.length} file(s) are larger than 25 MB and will be refused.</div>}
        {upload.error && <ErrorBox error={upload.error} title="Upload failed" />}

        <button className="button" disabled={files.length === 0 || upload.isPending || !!needsCompany} onClick={() => upload.mutate()}>
          {upload.isPending ? 'Uploading…' : `Upload ${files.length || ''} ${files.length === 1 ? 'file' : 'files'}`}
        </button>

        {result && (
          <div className="alert alert-ok" role="status">
            {result.accepted.filter(a => !a.duplicate).length} uploaded and queued for extraction.
            {result.accepted.some(a => a.duplicate) && ` ${result.accepted.filter(a => a.duplicate).length} were already uploaded before.`}
            {result.rejected.map(r => <div key={r.fileName} className="error-text">{r.fileName}: {r.error}</div>)}
          </div>
        )}
      </div>

      <h2>Recent uploads</h2>
      {documents.isLoading ? <Loading /> : documents.error ? <ErrorBox error={documents.error} /> : !documents.data?.length ? (
        <Empty>Nothing uploaded yet.</Empty>
      ) : (
        <table className="grid">
          <thead>
            <tr><th>File</th><th>Company</th><th>Uploaded</th><th>By</th><th>Status</th><th>Invoice</th></tr>
          </thead>
          <tbody>
            {documents.data.map(d => (
              <tr key={d.id}>
                <td>{d.fileName}<div className="muted small">{bytes(d.sizeBytes)}</div></td>
                <td>{d.companyCode ? companyName(d.companyCode) : <span className="muted">From invoice</span>}</td>
                <td>{dateTime(d.uploadedAt)}</td>
                <td className="small">{d.uploadedBy}</td>
                <td>
                  <StatusBadge status={d.status} />
                  {d.status === 'Queued' && (d.attempts ?? 0) > 0 && <div className="muted small">retry {d.attempts}</div>}
                  {d.error && <div className="error-text small">{d.error}</div>}
                </td>
                <td>{d.invoiceId ? <Link to={`/invoices/${d.invoiceId}`}>Open</Link> : '–'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  )
}
