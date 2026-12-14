import { useEffect, useState, type FormEvent } from 'react'
import {
  createRequestApprover,
  deactivateRequestApprover,
  listApproverAccounts,
  listRequestApprovers,
  updateRequestApprover,
  type ApproverAccount,
  type RequestApprover,
} from '../../api/approvers'
import { ApiFailure } from '../../api/client'
import { listOrganizations, listUnits, type OrganizationSummary, type OrgUnit } from '../../api/org'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { CatalogsNav } from '../catalogs/CatalogsNav'
import { t } from '../../i18n/language'

type Scope = 'unit' | 'organization' | 'tenant'

/**
 * V2-046. The fixed approver catalogue: the scope (unit, organization or tenant), the level and an
 * active account with the Aprobador role. Adding an approver changes the chain of the next request
 * that falls in its scope; deactivating keeps the row and takes it out of the chain.
 */
export function RequestApproverScreen() {
  const [approvers, setApprovers] = useState<RequestApprover[]>([])
  const [accounts, setAccounts] = useState<ApproverAccount[]>([])
  const [units, setUnits] = useState<OrgUnit[]>([])
  const [organizations, setOrganizations] = useState<OrganizationSummary[]>([])
  const [scope, setScope] = useState<Scope>('unit')
  const [unitId, setUnitId] = useState('')
  const [organizationId, setOrganizationId] = useState('')
  const [level, setLevel] = useState('1')
  const [userId, setUserId] = useState('')
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [busy, setBusy] = useState<string | null>(null)

  useEffect(() => {
    let alive = true
    const token = currentToken()

    Promise.all([
      listRequestApprovers(token),
      listApproverAccounts(token),
      listUnits(token),
      listOrganizations(token),
    ])
      .then(([nextApprovers, nextAccounts, nextUnits, nextOrganizations]) => {
        if (!alive) {
          return
        }

        setApprovers(nextApprovers)
        setAccounts(nextAccounts)
        setUnits(nextUnits.filter((unit) => unit.active))
        setOrganizations(nextOrganizations)
      })
      .catch((error) => alive && setFailure(error instanceof ApiFailure ? error : null))

    return () => {
      alive = false
    }
  }, [])

  async function refresh() {
    const token = currentToken()
    const [nextApprovers, nextAccounts] = await Promise.all([
      listRequestApprovers(token),
      listApproverAccounts(token),
    ])
    setApprovers(nextApprovers)
    setAccounts(nextAccounts)
  }

  async function add(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy('create')
    setFailure(null)

    try {
      await createRequestApprover(currentToken(), {
        unitId: scope === 'unit' ? unitId : undefined,
        organizationId: scope === 'organization' ? organizationId : undefined,
        level: Number(level),
        userId,
      })
      setUserId('')
      setLevel('1')
      await refresh()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(null)
    }
  }

  async function toggle(approver: RequestApprover) {
    setBusy(approver.id)
    setFailure(null)

    try {
      if (approver.active) {
        await deactivateRequestApprover(currentToken(), approver.id)
      } else {
        await updateRequestApprover(currentToken(), approver.id, { active: true })
      }

      await refresh()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(null)
    }
  }

  const canAdd =
    userId.length > 0 &&
    (scope === 'tenant' || (scope === 'unit' ? unitId.length > 0 : organizationId.length > 0))

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Aprobadores de solicitudes', 'Request approvers')}</h1>
          <p className="meta">
            {t(
              'Un aprobador fijo ocupa un nivel de la cadena de la unidad, la organización o todo el tenant. Dirección cierra siempre la cadena.',
              'A fixed approver occupies one level of the chain for the unit, the organization or the entire tenant. Direction always closes the chain.',
            )}
          </p>
        </div>
      </header>

      <CatalogsNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'VALIDATION_FAILED'
              ? t(
                  'Revisa el ámbito, el nivel y la cuenta: la cuenta debe tener rol Aprobador y el nivel no puede repetirse.',
                  'Check the scope, the level and the account: the account must have the Approver role and the level cannot repeat.',
                )
              : t(
                  'No se pudo completar la operación de aprobadores.',
                  'The approver operation could not be completed.',
                )
          }
        />
      ) : null}

      <section className="panel" aria-labelledby="approver-new-title">
        <h2 id="approver-new-title">{t('Agregar aprobador', 'Add approver')}</h2>

        <form className="portal__form" onSubmit={add}>
          <div className="inline-fields">
            <div className="field">
              <label className="field__label" htmlFor="approver-scope">
                {t('Ámbito', 'Scope')}
              </label>
              <select
                id="approver-scope"
                className="field__input"
                value={scope}
                onChange={(event) => setScope(event.target.value as Scope)}
              >
                <option value="unit">{t('Unidad', 'Unit')}</option>
                <option value="organization">{t('Organización', 'Organization')}</option>
                <option value="tenant">{t('Todo el tenant', 'Entire tenant')}</option>
              </select>
            </div>

            {scope === 'unit' ? (
              <div className="field">
                <label className="field__label" htmlFor="approver-unit">
                  {t('Unidad', 'Unit')}
                </label>
                <select
                  id="approver-unit"
                  className="field__input"
                  value={unitId}
                  onChange={(event) => setUnitId(event.target.value)}
                >
                  <option value="">{t('Elige una unidad', 'Choose a unit')}</option>
                  {units.map((unit) => (
                    <option key={unit.id} value={unit.id}>
                      {unit.name}
                    </option>
                  ))}
                </select>
              </div>
            ) : null}

            {scope === 'organization' ? (
              <div className="field">
                <label className="field__label" htmlFor="approver-organization">
                  {t('Organización', 'Organization')}
                </label>
                <select
                  id="approver-organization"
                  className="field__input"
                  value={organizationId}
                  onChange={(event) => setOrganizationId(event.target.value)}
                >
                  <option value="">{t('Elige una organización', 'Choose an organization')}</option>
                  {organizations.map((organization) => (
                    <option key={organization.id} value={organization.id}>
                      {organization.name}
                    </option>
                  ))}
                </select>
              </div>
            ) : null}

            <div className="field">
              <label className="field__label" htmlFor="approver-level">
                {t('Nivel', 'Level')}
              </label>
              <input
                id="approver-level"
                className="field__input"
                type="number"
                min={1}
                max={10}
                value={level}
                onChange={(event) => setLevel(event.target.value)}
              />
            </div>

            <div className="field">
              <label className="field__label" htmlFor="approver-account">
                {t('Cuenta', 'Account')}
              </label>
              <select
                id="approver-account"
                className="field__input"
                value={userId}
                onChange={(event) => setUserId(event.target.value)}
              >
                <option value="">
                  {t('Elige una cuenta con rol Aprobador', 'Choose an account with the Approver role')}
                </option>
                {accounts.map((account) => (
                  <option key={account.id} value={account.id}>
                    {account.fullName} · {account.email}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="form__actions">
            <Button type="submit" loading={busy === 'create'} disabled={!canAdd}>
              {t('Agregar aprobador', 'Add approver')}
            </Button>
          </div>
        </form>
      </section>

      <section className="panel" aria-labelledby="approver-list-title">
        <h2 id="approver-list-title">{t('Aprobadores fijos', 'Fixed approvers')}</h2>

        {approvers.length === 0 ? (
          <p className="empty">
            {t(
              'Todavía no hay aprobadores fijos; la cadena usa encargado y Dirección.',
              'There are no fixed approvers yet; the chain uses the manager and Direction.',
            )}
          </p>
        ) : (
          <Table>
            <thead>
              <tr>
                <th scope="col">{t('Ámbito', 'Scope')}</th>
                <th scope="col">{t('Nivel', 'Level')}</th>
                <th scope="col">{t('Cuenta', 'Account')}</th>
                <th scope="col">{t('Estado', 'Status')}</th>
                <th scope="col">{t('Acciones', 'Actions')}</th>
              </tr>
            </thead>
            <tbody>
              {approvers.map((approver) => (
                <tr key={approver.id}>
                  <td>
                    {approver.unitName ??
                      approver.organizationName ??
                      t('Todo el tenant', 'Entire tenant')}
                  </td>
                  <td className="mono">{approver.level}</td>
                  <td>
                    <p>{approver.userFullName}</p>
                    <p className="meta">{approver.userEmail}</p>
                  </td>
                  <td>
                    <span className={approver.active ? 'chip chip--open' : 'chip chip--paused'}>
                      {approver.active ? t('Activo', 'Active') : t('Inactivo', 'Inactive')}
                    </span>
                  </td>
                  <td>
                    <button
                      type="button"
                      className="link"
                      disabled={busy === approver.id}
                      onClick={() => void toggle(approver)}
                    >
                      {approver.active ? t('Desactivar', 'Deactivate') : t('Activar', 'Activate')}
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </Table>
        )}
      </section>
    </article>
  )
}
