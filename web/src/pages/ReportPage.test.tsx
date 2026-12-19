import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { WasteReport } from '../api/types'
import ReportPage from './ReportPage'

const report: WasteReport = {
  rulesVersion: '2026-12-16.1', rulesDraft: true, from: null, to: null, company: null, unit: 'kg', totalKg: 9034,
  rows: [
    { companyCode: 'CONTOSO', period: '2025-04', wasteStreamId: 'PHARMA', wasteStream: 'Pharmaceutical waste', treatment: 'Incineration', quantityKg: 453, estimatedKg: 0, activities: 1, invoices: 1, uncalculatedActivities: 0 },
    { companyCode: 'CONTOSO', period: '2025-04', wasteStreamId: 'CARDBOARD', wasteStream: 'Paper and cardboard', treatment: 'Recycling', quantityKg: 331, estimatedKg: 331, activities: 2, invoices: 1, uncalculatedActivities: 0 },
    { companyCode: 'NORTHWIND', period: '2025-05', wasteStreamId: 'GENERAL_EFW', wasteStream: 'General waste', treatment: 'Energy recovery', quantityKg: 8250, estimatedKg: 0, activities: 1, invoices: 1, uncalculatedActivities: 0 },
  ],
  pendingReviewKg: 0, pendingReviewInvoices: 1, uncalculatedActivities: 6,
}

function mockApi() {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    const body = url.startsWith('/api/reports/waste') ? report : url.startsWith('/api/companies') ? [] : {}
    return new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } })
  }))
}

describe('ReportPage', () => {
  afterEach(() => vi.unstubAllGlobals())

  it('shows totals per company, the draft warning and what is still in review', async () => {
    mockApi()
    render(
      <QueryClientProvider client={new QueryClient()}>
        <MemoryRouter><ReportPage /></MemoryRouter>
      </QueryClientProvider>,
    )
    expect(await screen.findByText(/DRAFT rules/)).toBeInTheDocument()
    expect(screen.getByText('Contoso total').closest('tr')).toHaveTextContent('784 kg')
    expect(screen.getByText('Northwind total').closest('tr')).toHaveTextContent('8,250 kg')
    expect(screen.getByText(/1 invoice still in review/)).toBeInTheDocument()
    expect(screen.getByText(/6 lines not yet calculable/)).toBeInTheDocument()
    expect(screen.getByText('Total').closest('tr')).toHaveTextContent('9,034 kg')
  })
})
