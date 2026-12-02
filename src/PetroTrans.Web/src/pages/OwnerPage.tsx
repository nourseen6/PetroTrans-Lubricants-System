import { useEffect, useState, type FormEvent } from 'react'
import {
  createTreasuryEntry,
  deleteTreasuryEntry,
  fetchOwnerAccount,
  type OwnerAccount,
  type OwnerAccountEntry,
  type TreasuryAccount,
} from '../api/operations'
import { useLocale } from '../i18n/LocaleContext'
import { ConfirmDialog, EmptyState, ErrorBanner } from '../ui/Feedback'
import { formatDate, formatMoney, parseAmount, todayIso } from '../ui/format'

type Kind = OwnerAccountEntry['category']

const incoming: Kind = 'owner_loan'

/** Mr. Nader's own page: loans he gives the company, their repayment, and his personal withdrawals. */
export function OwnerPage() {
  const { t } = useLocale()
  const o = t.owner
  const [data, setData] = useState<OwnerAccount | null>(null)
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [kind, setKind] = useState<Kind>(incoming)
  const [account, setAccount] = useState<TreasuryAccount>('cash')
  const [occurredOn, setOccurredOn] = useState(todayIso)
  const [amount, setAmount] = useState('')
  const [description, setDescription] = useState('')
  const [notes, setNotes] = useState('')
  const [error, setError] = useState<unknown>(null)
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const [deleteTarget, setDeleteTarget] = useState<OwnerAccountEntry | null>(null)

  async function refresh() {
    setData(await fetchOwnerAccount(from || undefined, to || undefined))
  }

  useEffect(() => {
    void refresh().catch((err: unknown) => setError(err))
  }, [from, to])

  function kindLabel(code: Kind) {
    return code === 'owner_loan' ? o.kindLoan : code === 'owner_loan_repayment' ? o.kindRepay : o.kindWithdrawal
  }

  function defaultDescription(code: Kind) {
    return code === 'owner_loan' ? 'سلفة من أ. نادر' : code === 'owner_loan_repayment' ? 'سداد سلفة لأ. نادر' : 'مسحوبات شخصية'
  }

  async function onSave(event: FormEvent) {
    event.preventDefault()
    const value = parseAmount(amount)
    if (value == null) return
    // Paying back more than is owed is possible (e.g. a loan not yet recorded), so ask instead of blocking.
    if (kind === 'owner_loan_repayment' && data && value > data.outstanding && !window.confirm(o.overpay)) return
    setBusy(true)
    setError(null)
    setMessage('')
    try {
      await createTreasuryEntry({
        occurredOn,
        direction: kind === incoming ? 'in' : 'out',
        category: kind,
        description: description.trim() || defaultDescription(kind),
        amount: value,
        notes: notes.trim() || null,
        account,
      })
      setAmount('')
      setDescription('')
      setNotes('')
      setMessage(o.saved)
      await refresh()
    } catch (err) {
      setError(err)
    } finally {
      setBusy(false)
    }
  }

  async function onDelete(id: string) {
    setBusy(true)
    setError(null)
    setDeleteTarget(null)
    try {
      await deleteTreasuryEntry(id)
      await refresh()
    } catch (err) {
      setError(err)
    } finally {
      setBusy(false)
    }
  }

  const rows = [...(data?.entries ?? [])].reverse()

  return (
    <section className="page">
      <div className="page-head">
        <div>
          <h1 className="page-title">{o.title}</h1>
          <p className="muted">{o.hint}</p>
        </div>
      </div>
      <ErrorBanner error={error} onRetry={() => void refresh()} />
      {message ? <p className="banner ok">{message}</p> : null}

      <div className="profile-kpi-grid">
        <div className="kpi-card">
          <span className="kpi-label">{o.loans}</span>
          <span className="kpi-value">{formatMoney(data?.totalLoans ?? 0)}</span>
        </div>
        <div className="kpi-card">
          <span className="kpi-label">{o.repaid}</span>
          <span className="kpi-value">{formatMoney(data?.totalRepaid ?? 0)}</span>
        </div>
        <div className="kpi-card">
          <span className="kpi-label">{o.outstanding}</span>
          <span className="kpi-value">{formatMoney(data?.outstanding ?? 0)}</span>
        </div>
        <div className="kpi-card">
          <span className="kpi-label">{o.withdrawals}</span>
          <span className="kpi-value">{formatMoney(data?.totalWithdrawals ?? 0)}</span>
        </div>
      </div>

      <form className="editor panel-card" onSubmit={(event) => void onSave(event)}>
        <h2 className="editor-title">{o.newEntry}</h2>
        <div className="form-grid">
          <label className="field">
            <span>{t.sales.date}</span>
            <input type="date" value={occurredOn} onChange={(event) => setOccurredOn(event.target.value)} required />
          </label>
          <label className="field">
            <span>{o.kind}</span>
            <select value={kind} onChange={(event) => setKind(event.target.value as Kind)}>
              {(['owner_loan', 'owner_loan_repayment', 'withdrawal'] as const).map((code) => (
                <option key={code} value={code}>{kindLabel(code)}</option>
              ))}
            </select>
          </label>
          <label className="field">
            <span>{o.account}</span>
            <select value={account} onChange={(event) => setAccount(event.target.value === 'bank' ? 'bank' : 'cash')}>
              <option value="cash">{o.cash}</option>
              <option value="bank">{o.bank}</option>
            </select>
          </label>
          <label className="field">
            <span>{t.sales.amount}</span>
            <input value={amount} onChange={(event) => setAmount(event.target.value)} required />
          </label>
        </div>
        <label className="field">
          <span>{o.description}</span>
          <input value={description} onChange={(event) => setDescription(event.target.value)} placeholder={defaultDescription(kind)} />
        </label>
        <label className="field">
          <span>{o.notes}</span>
          <input value={notes} onChange={(event) => setNotes(event.target.value)} />
        </label>
        <button className="primary-btn toolbar-btn" type="submit" disabled={busy}>
          {busy ? t.loading : t.save}
        </button>
      </form>

      <div className="toolbar panel-card">
        <label className="field">
          <span>{o.from}</span>
          <input type="date" value={from} onChange={(event) => setFrom(event.target.value)} />
        </label>
        <label className="field">
          <span>{o.to}</span>
          <input type="date" value={to} onChange={(event) => setTo(event.target.value)} />
        </label>
        {from || to ? (
          <button className="btn-ghost" type="button" onClick={() => { setFrom(''); setTo('') }}>{o.all}</button>
        ) : null}
      </div>

      <section className="panel-card">
        {rows.length === 0 ? (
          <EmptyState title={o.empty} />
        ) : (
          <div className="history-scroll">
            <table className="data-table compact">
              <thead>
                <tr>
                  <th>{t.sales.date}</th>
                  <th>{o.kind}</th>
                  <th>{o.description}</th>
                  <th>{o.account}</th>
                  <th>{t.sales.amount}</th>
                  <th>{o.balanceAfter}</th>
                  <th />
                </tr>
              </thead>
              <tbody>
                {rows.map((row) => (
                  <tr key={row.id}>
                    <td>{formatDate(row.occurredOn)}</td>
                    <td>{kindLabel(row.category)}</td>
                    <td>{row.description}{row.notes ? <span className="muted"> · {row.notes}</span> : null}</td>
                    <td>{row.account === 'bank' ? o.bank : o.cash}</td>
                    <td>{formatMoney(row.amount)}</td>
                    <td>{row.category === 'withdrawal' ? '—' : formatMoney(row.loanBalance)}</td>
                    <td>
                      <button type="button" className="link-btn" disabled={busy} onClick={() => setDeleteTarget(row)}>
                        {o.delete}
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {deleteTarget ? (
        <ConfirmDialog
          title={o.delete}
          body={o.deleteConfirm}
          confirmLabel={o.delete}
          onConfirm={() => void onDelete(deleteTarget.id)}
          onCancel={() => setDeleteTarget(null)}
        />
      ) : null}
    </section>
  )
}
