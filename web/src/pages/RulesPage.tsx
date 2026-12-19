import { useQuery } from '@tanstack/react-query'
import { api } from '../api/client'
import { date, methodLabel } from '../format'
import { ErrorBox, Loading } from '../components/ui'

export default function RulesPage() {
  const rules = useQuery({ queryKey: ['rules'], queryFn: api.rules })
  if (rules.isLoading) return <Loading />
  if (rules.error || !rules.data) return <ErrorBox error={rules.error} />
  const r = rules.data
  return (
    <section>
      <h1>Calculation rules</h1>
      <p>
        Version <strong>{r.version}</strong>, effective from {date(r.effectiveFrom)}, reported in {r.reportingUnit}.{' '}
        {r.approvedBy ? <>Approved by {r.approvedBy}.</> : <span className="badge badge-needsreview">Draft – not approved</span>}
      </p>
      {r.status && <p className="muted">{r.status}</p>}
      <p className="muted small">These come from <code>config/calculation-rules.json</code>. Change them there, restart the API, then use “Recalculate kg” on open invoices.</p>

      <h2>Order of calculation</h2>
      <ol>
        <li>Levy lines ({methodLabel.EX001}) and charges, notes, subtotals ({methodLabel.EX002}) are left out.</li>
        <li>W001 – {methodLabel.W001} from the invoice.</li>
        <li>W003 – {methodLabel.W003} when the unit is tonnes.</li>
        <li>W002 – {methodLabel.W002} below (an estimate).</li>
        <li>Anything else goes to review. Credit lines give negative kg.</li>
      </ol>

      <h2>Bin weights</h2>
      <table className="grid">
        <thead><tr><th>Bin</th><th>Also written as</th><th className="num">kg per bin</th><th>Source</th></tr></thead>
        <tbody>
          {r.binWeights.map(b => (
            <tr key={b.binSize} className={b.note?.includes('PLACEHOLDER') ? 'problem' : ''}>
              <td>{b.binSize}</td><td>{b.aliases.join(', ')}</td><td className="num">{b.kgPerBin}</td><td className="small">{b.note}</td>
            </tr>
          ))}
        </tbody>
      </table>

      <h2>Waste streams</h2>
      <p className="muted small">The first rule whose words appear in the line description wins.</p>
      <table className="grid">
        <thead><tr><th>Stream</th><th>Treatment</th><th>Description contains</th><th>Only for vendor</th><th>Note</th></tr></thead>
        <tbody>
          {r.wasteStreams.map((s, n) => (
            <tr key={n} className={s.note?.includes('PLACEHOLDER') ? 'problem' : ''}>
              <td>{s.name} <span className="muted small">{s.id}</span></td><td>{s.treatment}</td>
              <td>{s.match.map(m => `“${m}”`).join(', ')}</td><td>{s.vendors.join(', ')}</td><td className="small">{s.note}</td>
            </tr>
          ))}
        </tbody>
      </table>

      <h2>Lines left out</h2>
      <table className="grid">
        <thead><tr><th>Rule</th><th>Name</th><th>Description contains</th><th>Line types</th></tr></thead>
        <tbody>
          {r.excludedLines.map(x => (
            <tr key={x.rule}><td>{x.rule}</td><td>{x.name}</td><td>{x.match.map(m => `“${m}”`).join(', ')}</td><td>{x.lineTypes.join(', ')}</td></tr>
          ))}
        </tbody>
      </table>
    </section>
  )
}
