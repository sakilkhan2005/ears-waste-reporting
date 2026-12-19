import { Link } from 'react-router-dom'
import type { InvoiceSummary } from '../api/types'
import { date, money, companyName } from '../format'
import { Empty, StatusBadge } from './ui'

export default function InvoiceTable({ invoices, showReasons = false }: { invoices: InvoiceSummary[]; showReasons?: boolean }) {
  if (invoices.length === 0) return <Empty>No invoices.</Empty>
  return (
    <table className="grid">
      <thead>
        <tr>
          <th>Vendor</th>
          <th>Invoice</th>
          <th>Date</th>
          <th>Company</th>
          <th className="num">Total inc GST</th>
          <th className="num">Lines</th>
          <th>Status</th>
          {showReasons && <th>Why it needs review</th>}
        </tr>
      </thead>
      <tbody>
        {invoices.map(i => (
          <tr key={i.id}>
            <td><Link to={`/invoices/${i.id}`}>{i.vendorName ?? 'Unknown vendor'}</Link></td>
            <td>{i.invoiceNumber ?? '–'}</td>
            <td>{date(i.invoiceDate)}</td>
            <td>{companyName(i.companyCode)}</td>
            <td className="num">{money(i.totalIncGst)}</td>
            <td className="num">{i.lineCount}</td>
            <td><StatusBadge status={i.status} /></td>
            {showReasons && (
              <td className="reasons">
                {i.reviewReasons.slice(0, 2).map((r, n) => <div key={n}>{r}</div>)}
                {i.reviewReasons.length > 2 && <div className="muted">+{i.reviewReasons.length - 2} more</div>}
              </td>
            )}
          </tr>
        ))}
      </tbody>
    </table>
  )
}
