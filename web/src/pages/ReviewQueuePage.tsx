import { useQuery } from '@tanstack/react-query'
import { api } from '../api/client'
import InvoiceTable from '../components/InvoiceTable'
import { ErrorBox, Loading } from '../components/ui'

export default function ReviewQueuePage() {
  const queue = useQuery({ queryKey: ['review-queue'], queryFn: api.reviewQueue })
  return (
    <section>
      <h1>Review queue</h1>
      <p className="muted">Invoices EARS could not finish on its own: the company is unclear, totals do not add up, or kg cannot be calculated. Oldest first.</p>
      {queue.isLoading ? <Loading /> : queue.error ? <ErrorBox error={queue.error} /> : <InvoiceTable invoices={queue.data ?? []} showReasons />}
    </section>
  )
}
