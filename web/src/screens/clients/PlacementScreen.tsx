import { useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import { listOrganizations, type OrganizationSummary } from '../../api/org'
import {
  clientReport,
  createClientUser,
  getClientProfile,
  listPlacements,
  saveClientProfile,
  setFeeStatus,
  type ClientProfile,
  type ClientReportRow,
  type Placement,
} from '../../api/placements'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { money } from '../../i18n/labels'

/**
 * V2-116, V2-118 and V2-119. The placements and their fees: the agency sees every client, the
 * client sees its own, and the agency keeps the fee percentage of each client.
 */
export function PlacementScreen() {
  const profile = signedInProfile()
  const isClient = profile?.roles.includes('client') ?? false
  const isTeam =
    profile?.roles.some(
      (role) =>
        role === 'recruiter' ||
        role === 'rh_manager' ||
        role === 'direction' ||
        role === 'administrator',
    ) ?? false
  const [organizations, setOrganizations] = useState<OrganizationSummary[]>([])
  const [organizationId, setOrganizationId] = useState('')
  const [placements, setPlacements] = useState<Placement[]>([])
  const [clientProfile, setClientProfile] = useState<ClientProfile | null>(null)
  const [report, setReport] = useState<ClientReportRow[]>([])
  const [feePercentage, setFeePercentage] = useState('')
  const [newEmail, setNewEmail] = useState('')
  const [newName, setNewName] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [notice, setNotice] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    listOrganizations(currentToken())
      .then((loaded) => {
        const clients = loaded.filter((row) => row.kind === 'client' && row.active)
        setOrganizations(clients)

        if (isClient) {
          setOrganizationId(clients[0]?.id ?? '')
        }
      })
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }, [isClient])

  useEffect(() => {
    let alive = true
    setLoading(true)
    setFailure(null)

    listPlacements(currentToken(), { organizationId: organizationId || undefined })
      .then((loaded) => {
        if (alive) {
          setPlacements(loaded)
          setLoading(false)
        }
      })
      .catch((error) => {
        if (alive) {
          setFailure(error instanceof ApiFailure ? error : null)
          setLoading(false)
        }
      })

    return () => {
      alive = false
    }
  }, [organizationId])

  useEffect(() => {
    if (!isTeam) {
      return
    }

    clientReport(currentToken())
      .then(setReport)
      .catch(() => setReport([]))
  }, [isTeam])

  useEffect(() => {
    if (!isTeam || !organizationId) {
      setClientProfile(null)
      return
    }

    getClientProfile(currentToken(), organizationId)
      .then((loaded) => {
        setClientProfile(loaded)
        setFeePercentage(String(loaded.feePercentage))
      })
      .catch(() => setClientProfile(null))
  }, [isTeam, organizationId])

  async function reload() {
    setPlacements(await listPlacements(currentToken(), { organizationId: organizationId || undefined }))
  }

  async function markPaid(placement: Placement) {
    setBusy(true)
    setFailure(null)

    try {
      await setFeeStatus(currentToken(), placement.id, placement.feeStatus === 'paid' ? 'pending' : 'paid')
      await reload()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  async function addUser() {
    if (!organizationId) {
      return
    }

    setBusy(true)
    setFailure(null)
    setNotice(null)

    try {
      await createClientUser(currentToken(), organizationId, {
        email: newEmail.trim(),
        fullName: newName.trim(),
        password: newPassword,
      })
      setNotice(`Cuenta creada para ${newEmail.trim()}.`)
      setNewEmail('')
      setNewName('')
      setNewPassword('')
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  async function saveProfile() {
    if (!organizationId) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      const saved = await saveClientProfile(currentToken(), organizationId, {
        feePercentage: Number(feePercentage),
      })
      setClientProfile(saved)
      await reload()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  const pending = placements
    .filter((placement) => placement.feeStatus === 'pending')
    .reduce((sum, placement) => sum + placement.feeAmount, 0)
  const paid = placements
    .filter((placement) => placement.feeStatus === 'paid')
    .reduce((sum, placement) => sum + placement.feeAmount, 0)

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Colocaciones</h1>
          <p className="meta">
            {isClient
              ? 'Las personas colocadas en tu organización y el honorario de cada una.'
              : 'Las colocaciones de la agencia y el honorario por cliente.'}
          </p>
        </div>
        {organizations.length > 0 ? (
          <label className="portal__choice">
            <span>Cliente</span>
            <select
              className="field__input"
              value={organizationId}
              onChange={(event) => setOrganizationId(event.target.value)}
            >
              {isTeam ? <option value="">Todos</option> : null}
              {organizations.map((organization) => (
                <option key={organization.id} value={organization.id}>
                  {organization.name}
                </option>
              ))}
            </select>
          </label>
        ) : null}
      </header>

      {failure ? (
        <ErrorNotice failure={failure} message={failure.message || 'No se pudieron leer las colocaciones.'} />
      ) : null}

      {!loading ? (
        <dl className="summary">
          <div>
            <dt>Colocaciones</dt>
            <dd className="mono">{placements.length}</dd>
          </div>
          <div>
            <dt>Honorarios pendientes</dt>
            <dd className="mono">{money(String(pending))}</dd>
          </div>
          <div>
            <dt>Honorarios pagados</dt>
            <dd className="mono">{money(String(paid))}</dd>
          </div>
        </dl>
      ) : null}

      {!loading && placements.length === 0 ? (
        <div className="empty">
          <p>No hay colocaciones para este filtro.</p>
        </div>
      ) : null}

      {!loading && placements.length > 0 ? (
        <table className="table">
          <caption className="visually-hidden">Colocaciones y honorarios</caption>
          <thead>
            <tr>
              <th scope="col">Candidato</th>
              <th scope="col">Cliente</th>
              <th scope="col">Inicio</th>
              <th scope="col">Salario</th>
              <th scope="col">%</th>
              <th scope="col">Honorario</th>
              <th scope="col">Estado</th>
              {isTeam ? <th scope="col">Acción</th> : null}
            </tr>
          </thead>
          <tbody>
            {placements.map((placement) => (
              <tr key={placement.id}>
                <td>{placement.candidateName}</td>
                <td>{placement.organizationName}</td>
                <td className="mono">{placement.startDate}</td>
                <td className="mono">{money(String(placement.salaryMonthly))}</td>
                <td className="mono">{placement.feePercentage}%</td>
                <td className="mono">{money(String(placement.feeAmount))}</td>
                <td>
                  <span className={placement.feeStatus === 'paid' ? 'chip chip--open' : 'chip chip--paused'}>
                    {placement.feeStatus === 'paid' ? 'Pagado' : 'Pendiente'}
                  </span>
                </td>
                {isTeam ? (
                  <td>
                    <button
                      type="button"
                      className="link"
                      disabled={busy}
                      onClick={() => void markPaid(placement)}
                    >
                      {placement.feeStatus === 'paid' ? 'Marcar pendiente' : 'Marcar pagado'}
                    </button>
                  </td>
                ) : null}
              </tr>
            ))}
          </tbody>
        </table>
      ) : null}

      {isTeam && report.length > 0 ? (
        <section className="panel" aria-labelledby="client-report-title">
          <h2 id="client-report-title">Reporte por cliente</h2>
          <table className="table">
            <caption className="visually-hidden">Envíos, colocaciones y honorarios por cliente</caption>
            <thead>
              <tr>
                <th scope="col">Cliente</th>
                <th scope="col">Enviados</th>
                <th scope="col">Aceptados</th>
                <th scope="col">Rechazados</th>
                <th scope="col">Colocaciones</th>
                <th scope="col">Pendiente</th>
                <th scope="col">Pagado</th>
              </tr>
            </thead>
            <tbody>
              {report.map((row) => (
                <tr key={row.organizationId}>
                  <td>{row.organizationName}</td>
                  <td className="mono">{row.sent}</td>
                  <td className="mono">{row.accepted}</td>
                  <td className="mono">{row.rejected}</td>
                  <td className="mono">{row.placements}</td>
                  <td className="mono">{money(String(row.feesPending))}</td>
                  <td className="mono">{money(String(row.feesPaid))}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      ) : null}

      {isTeam && organizationId && clientProfile ? (
        <section className="panel" aria-labelledby="client-profile-title">
          <h2 id="client-profile-title">Configuración del cliente</h2>
          <div className="inline-fields">
            <div className="field">
              <label className="field__label" htmlFor="fee-percentage">
                Honorario (% del salario mensual)
              </label>
              <input
                id="fee-percentage"
                className="field__input"
                type="number"
                min="0"
                max="100"
                value={feePercentage}
                onChange={(event) => setFeePercentage(event.target.value)}
              />
            </div>
            <div className="row-actions">
              <Button loading={busy} onClick={() => void saveProfile()}>
                Guardar honorario
              </Button>
            </div>
          </div>
          <p className="meta">
            El porcentaje aplica a las colocaciones nuevas; las anteriores conservan el suyo.
          </p>

          <h3>Cuenta del cliente</h3>
          {notice ? <p className="meta" role="status">{notice}</p> : null}
          <div className="inline-fields">
            <div className="field">
              <label className="field__label" htmlFor="client-user-email">
                Correo
              </label>
              <input
                id="client-user-email"
                className="field__input"
                type="email"
                value={newEmail}
                onChange={(event) => setNewEmail(event.target.value)}
              />
            </div>
            <div className="field">
              <label className="field__label" htmlFor="client-user-name">
                Nombre
              </label>
              <input
                id="client-user-name"
                className="field__input"
                value={newName}
                onChange={(event) => setNewName(event.target.value)}
              />
            </div>
            <div className="field">
              <label className="field__label" htmlFor="client-user-password">
                Contraseña inicial
              </label>
              <input
                id="client-user-password"
                className="field__input"
                type="password"
                value={newPassword}
                onChange={(event) => setNewPassword(event.target.value)}
              />
            </div>
            <div className="row-actions">
              <Button loading={busy} onClick={() => void addUser()}>
                Crear cuenta
              </Button>
            </div>
          </div>
        </section>
      ) : null}
    </article>
  )
}
