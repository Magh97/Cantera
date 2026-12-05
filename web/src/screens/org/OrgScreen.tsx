import { useEffect, useMemo, useState } from 'react'
import { ApiFailure } from '../../api/client'
import {
  createUnit,
  importOrganization,
  listOrganizations,
  listPositions,
  listUnits,
  moveUnit,
  setUnitActive,
  updateUnit,
  withDescendants,
  type OrganizationImportResult,
  type OrganizationSummary,
  type OrgPosition,
  type OrgUnit,
} from '../../api/org'
import { listEmployees, type Employee } from '../../api/employees'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { CatalogsNav } from '../catalogs/CatalogsNav'

interface Node {
  unit: OrgUnit
  children: Node[]
}

function buildTree(units: OrgUnit[]): Node[] {
  const nodes = new Map<string, Node>(units.map((unit) => [unit.id, { unit, children: [] }]))
  const roots: Node[] = []

  for (const node of nodes.values()) {
    if (node.unit.parentId && nodes.has(node.unit.parentId)) {
      nodes.get(node.unit.parentId)!.children.push(node)
    } else {
      roots.push(node)
    }
  }

  const sort = (list: Node[]) => {
    list.sort((left, right) => left.unit.code.localeCompare(right.unit.code))
    list.forEach((node) => sort(node.children))
  }

  sort(roots)
  return roots
}

/**
 * UI.md section 6: reparenting that would create a cycle is blocked before submit, and the reason
 * is in the dialog. The select simply does not offer the unit or its descendants, and the note
 * says why they are missing — a disappearance without an explanation is worse than a refusal.
 */
export function OrgScreen() {
  const [units, setUnits] = useState<OrgUnit[]>([])
  const [positions, setPositions] = useState<OrgPosition[]>([])
  const [employees, setEmployees] = useState<Employee[]>([])
  const [organizations, setOrganizations] = useState<OrganizationSummary[]>([])
  const [organizationId, setOrganizationId] = useState('')
  const [workbook, setWorkbook] = useState<File | null>(null)
  const [importResult, setImportResult] = useState<OrganizationImportResult | null>(null)
  const [importBusy, setImportBusy] = useState(false)
  const [moving, setMoving] = useState<OrgUnit | null>(null)
  const [target, setTarget] = useState<string>('')
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [code, setCode] = useState('')
  const [name, setName] = useState('')
  const [kind, setKind] = useState('department')
  const [newParent, setNewParent] = useState('')
  const [busy, setBusy] = useState(false)

  function load() {
    Promise.all([
      listUnits(currentToken()),
      listPositions(currentToken()),
      listEmployees(currentToken(), 'active'),
      listOrganizations(currentToken()),
    ])
      .then(([unitList, positionList, roster, organizationList]) => {
        setUnits(unitList)
        setPositions(positionList)
        setEmployees(roster)
        setOrganizations(organizationList)
        setOrganizationId((current) => current || organizationList[0]?.id || '')
      })
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }

  useEffect(load, [])

  const tree = useMemo(() => buildTree(units), [units])

  const holders = useMemo(() => {
    const count = new Map<string, number>()

    for (const employee of employees) {
      count.set(employee.positionId, (count.get(employee.positionId) ?? 0) + 1)
    }

    return count
  }, [employees])

  const blocked = moving ? withDescendants(units, moving.id) : new Set<string>()
  const allowed = units.filter((unit) => !blocked.has(unit.id))

  async function confirmMove() {
    if (!moving) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      await moveUnit(currentToken(), moving.id, target || null)
      setMoving(null)
      setTarget('')
      load()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  async function toggle(unit: OrgUnit) {
    setFailure(null)

    try {
      await setUnitActive(currentToken(), unit.id, !unit.active)
      load()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    }
  }

  async function assignManager(unit: OrgUnit, managerEmployeeId: string) {
    setFailure(null)

    try {
      await updateUnit(currentToken(), unit.id, { managerEmployeeId: managerEmployeeId || null })
      load()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    }
  }

  async function addUnit(event: React.FormEvent) {
    event.preventDefault()
    setBusy(true)
    setFailure(null)

    try {
      await createUnit(currentToken(), code, name, newParent || null, kind)
      setCode('')
      setName('')
      load()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  async function runImport(preview: boolean) {
    if (!organizationId || !workbook) {
      return
    }

    setImportBusy(true)
    setFailure(null)

    try {
      const result = await importOrganization(currentToken(), organizationId, workbook, preview)
      setImportResult(result)

      if (!preview && result.applied) {
        load()
      }
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setImportBusy(false)
    }
  }

  function renderNode(node: Node) {
    return (
      <li key={node.unit.id} className="tree__node">
        <div className={node.unit.active ? 'tree__row' : 'tree__row tree__row--retired'}>
          <span className="mono tree__code">{node.unit.code}</span>
          <span>{node.unit.name}</span>
          <span className="tag">{node.unit.kind}</span>
          {!node.unit.active ? <span className="tag">retirada</span> : null}
          <select
            className="field__input tree__lead"
            aria-label={`Encargado de ${node.unit.name}`}
            value={node.unit.managerEmployeeId ?? ''}
            onChange={(event) => void assignManager(node.unit, event.target.value)}
          >
            <option value="">Sin encargado</option>
            {employees
              .filter((employee) => employee.status === 'active')
              .map((employee) => (
                <option key={employee.id} value={employee.id}>
                  {employee.fullName}
                </option>
              ))}
          </select>
          <span className="tree__actions">
            <Button
              variant="quiet"
              onClick={() => {
                setMoving(node.unit)
                setTarget(node.unit.parentId ?? '')
              }}
            >
              Mover
            </Button>
            <Button variant="quiet" onClick={() => void toggle(node.unit)}>
              {node.unit.active ? 'Retirar' : 'Reactivar'}
            </Button>
          </span>
        </div>
        {node.children.length > 0 ? <ul className="tree__children">{node.children.map(renderNode)}</ul> : null}
      </li>
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Unidades y cargos</h1>
          <p className="meta">
            La estructura de la empresa y las sillas que la componen. Mover una unidad dentro de sí
            misma rompería el organigrama, así que no se ofrece.
          </p>
        </div>
      </header>

      <CatalogsNav />

      {failure ? <ErrorNotice failure={failure} message="No se pudo completar la operación de organización." /> : null}

      <section className="panel" aria-labelledby="importar-titulo">
        <h2 id="importar-titulo">Importar estructura</h2>
        <p className="meta">
          Un libro Excel con las hojas Unidades, Puestos y Empleados para una organización. La
          previsualización valida sin escribir; si una fila falla, no se aplica ninguna.
        </p>

        <div className="form__row">
          <div className="field">
            <label className="field__label" htmlFor="importar-organizacion">
              Organización
            </label>
            <select
              id="importar-organizacion"
              className="field__input"
              value={organizationId}
              onChange={(event) => setOrganizationId(event.target.value)}
            >
              {organizations.map((organization) => (
                <option key={organization.id} value={organization.id}>
                  {organization.code} · {organization.name}
                </option>
              ))}
            </select>
          </div>

          <div className="field">
            <label className="field__label" htmlFor="importar-archivo">
              Libro
            </label>
            <input
              id="importar-archivo"
              className="field__input"
              type="file"
              accept=".xlsx"
              onChange={(event) => setWorkbook(event.target.files?.[0] ?? null)}
            />
          </div>
        </div>

        {organizations.length === 0 ? (
          <p className="note">No hay organizaciones en tu alcance; pide una membresía antes de importar.</p>
        ) : null}

        <div className="form__actions">
          <Button
            variant="quiet"
            loading={importBusy}
            disabled={!organizationId || !workbook}
            onClick={() => void runImport(true)}
          >
            Previsualizar
          </Button>
          <Button
            loading={importBusy}
            disabled={!organizationId || !workbook}
            onClick={() => void runImport(false)}
          >
            Aplicar
          </Button>
        </div>

        {importResult ? (
          <div className="import-result">
            <p className="meta">
              {importResult.preview ? 'Previsualización' : importResult.applied ? 'Aplicado' : 'No aplicado'} ·{' '}
              {importResult.created} creados · {importResult.updated} actualizados ·{' '}
              {importResult.invited} invitados · {importResult.rejected} rechazados
            </p>
            {importResult.rows.some((row) => row.status === 'rejected') ? (
              <table className="table">
                <thead>
                  <tr>
                    <th>Hoja</th>
                    <th>Fila</th>
                    <th>Clave</th>
                    <th>Motivo</th>
                  </tr>
                </thead>
                <tbody>
                  {importResult.rows
                    .filter((row) => row.status === 'rejected')
                    .map((row) => (
                      <tr key={`${row.sheet}-${row.line}-${row.key}`}>
                        <td>{row.sheet}</td>
                        <td>{row.line}</td>
                        <td className="mono">{row.key}</td>
                        <td>{row.message ?? row.code}</td>
                      </tr>
                    ))}
                </tbody>
              </table>
            ) : null}
          </div>
        ) : null}
      </section>

      {moving ? (
        <section className="panel" role="dialog" aria-labelledby="mover-titulo">
          <h2 id="mover-titulo">Mover «{moving.name}»</h2>

          <div className="field">
            <label className="field__label" htmlFor="nuevo-padre">
              Nueva unidad padre
            </label>
            <select
              id="nuevo-padre"
              className="field__input"
              value={target}
              onChange={(event) => setTarget(event.target.value)}
            >
              <option value="">Sin padre: queda en la raíz</option>
              {allowed.map((unit) => (
                <option key={unit.id} value={unit.id}>
                  {unit.code} · {unit.name}
                </option>
              ))}
            </select>
          </div>

          <p className="note">
            No aparecen «{moving.name}» ni{' '}
            {blocked.size === 1
              ? 'las unidades que dependen de ella'
              : `las ${blocked.size - 1} unidades que dependen de ella`}
            : mover una unidad dentro de su propio árbol cerraría un ciclo.
          </p>

          <div className="form__actions">
            <Button loading={busy} onClick={() => void confirmMove()}>
              Mover
            </Button>
            <Button variant="quiet" onClick={() => setMoving(null)}>
              Cancelar
            </Button>
          </div>
        </section>
      ) : null}

      {tree.length === 0 ? (
        <div className="empty">
          <p>
            Todavía no hay unidades. La primera es la raíz del organigrama; de ella cuelgan las demás.
          </p>
        </div>
      ) : (
        <ul className="tree">{tree.map(renderNode)}</ul>
      )}

      <form className="form" onSubmit={addUnit}>
        <h2>Agregar una unidad</h2>
        <div className="form__row">
          <Field label="Clave" type="text" value={code} onChange={setCode} autoComplete="off" />
          <Field label="Nombre" type="text" value={name} onChange={setName} autoComplete="off" />
        </div>

        <div className="field">
          <label className="field__label" htmlFor="unidad-tipo">
            Tipo
          </label>
          <select
            id="unidad-tipo"
            className="field__input"
            value={kind}
            onChange={(event) => setKind(event.target.value)}
          >
            <option value="direction">Dirección</option>
            <option value="management">Gerencia</option>
            <option value="department">Departamento</option>
            <option value="area">Área</option>
          </select>
        </div>

        <div className="field">
          <label className="field__label" htmlFor="padre">
            Unidad padre
          </label>
          <select id="padre" className="field__input" value={newParent} onChange={(event) => setNewParent(event.target.value)}>
            <option value="">Sin padre: será la raíz</option>
            {units
              .filter((unit) => unit.active)
              .map((unit) => (
                <option key={unit.id} value={unit.id}>
                  {unit.code} · {unit.name}
                </option>
              ))}
          </select>
        </div>

        <div className="form__actions">
          <Button type="submit" loading={busy}>
            Agregar unidad
          </Button>
        </div>
      </form>

      <section className="form__section" aria-labelledby="cargos">
        <h2 id="cargos">Cargos</h2>
        <p className="meta">
          Cada cargo pertenece a una unidad. La marca de plaza única es la que impide que dos personas
          ocupen la misma silla.
        </p>

        <table className="table">
          <caption className="visually-hidden">Cargos de la organización</caption>
          <thead>
            <tr>
              <th scope="col">Clave</th>
              <th scope="col">Cargo</th>
              <th scope="col">Unidad</th>
              <th scope="col" className="table__number">Ocupantes</th>
              <th scope="col">Plaza</th>
            </tr>
          </thead>
          <tbody>
            {positions.map((position) => (
              <tr key={position.id}>
                <td className="mono">{position.code}</td>
                <td>{position.title}</td>
                <td>{units.find((unit) => unit.id === position.unitId)?.name ?? '—'}</td>
                <td className="table__number mono">{holders.get(position.id) ?? 0}</td>
                <td>{position.singleHeadcount ? 'Única' : 'Varias'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>
    </article>
  )
}
