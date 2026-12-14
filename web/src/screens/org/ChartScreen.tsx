import { useEffect, useMemo, useState } from 'react'
import { ApiFailure } from '../../api/client'
import { listUnits, loadChart, type Chart, type ChartPosition, type ChartUnit, type OrgUnit } from '../../api/org'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { t } from '../../i18n/language'
import { CatalogsNav } from '../catalogs/CatalogsNav'

type Mode = 'tabla' | 'arbol' | 'grafo'

const modes: { key: Mode; label: string }[] = [
  { key: 'tabla', label: t('Tabla', 'Table') },
  { key: 'arbol', label: t('Árbol', 'Tree') },
  { key: 'grafo', label: t('Grafo', 'Graph') },
]

interface PlacedPosition extends ChartPosition {
  unitName: string
}

function flattenPositions(units: ChartUnit[]): PlacedPosition[] {
  return units.flatMap((unit) => [
    ...unit.positions.map((position) => ({ ...position, unitName: unit.name })),
    ...flattenPositions(unit.children),
  ])
}

function flattenUnits(units: ChartUnit[]): ChartUnit[] {
  return units.flatMap((unit) => [unit, ...flattenUnits(unit.children)])
}

/**
 * ORG-15. The chain upward is walked over the positions the response carries, so it is exactly
 * the line the endpoint describes: same identifiers, same order, no second query that could
 * disagree with the tree being looked at.
 */
function chainOf(positions: PlacedPosition[], id: string): PlacedPosition[] {
  const byId = new Map(positions.map((position) => [position.id, position]))
  const chain: PlacedPosition[] = []
  const seen = new Set<string>()
  let current = byId.get(id)

  while (current && !seen.has(current.id)) {
    seen.add(current.id)
    chain.unshift(current)
    current = current.parentPositionId ? byId.get(current.parentPositionId) : undefined
  }

  return chain
}

/**
 * ORG-14 and ORG-15. One request feeds the three modes; the scope is a unit, the selection is a
 * position. Selecting a unit asks the API for that subtree, so what the tree draws is what the
 * endpoint answered. Selecting a position does not refetch: it highlights the chain and lists the
 * direct reports, and both come from the same response.
 */
export function ChartScreen() {
  const [units, setUnits] = useState<OrgUnit[]>([])
  const [chart, setChart] = useState<Chart | null>(null)
  const [scope, setScope] = useState('')
  const [selected, setSelected] = useState<string | null>(null)
  const [mode, setMode] = useState<Mode>('tabla')
  const [expanded, setExpanded] = useState<Set<string>>(new Set())
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [loading, setLoading] = useState(true)

  useEffect(() => {
    listUnits(currentToken())
      .then(setUnits)
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }, [])

  useEffect(() => {
    let alive = true

    loadChart(currentToken(), scope || undefined)
      .then((loaded) => {
        if (alive) {
          setChart(loaded)
          setSelected(null)
          setLoading(false)
        }
      })
      .catch((error) => {
        if (alive) {
          setFailure(error instanceof ApiFailure ? error : null)
          setChart(null)
          setLoading(false)
        }
      })

    return () => {
      alive = false
    }
  }, [scope])

  const positions = useMemo(() => (chart ? flattenPositions(chart.roots) : []), [chart])
  const chartUnits = useMemo(() => (chart ? flattenUnits(chart.roots) : []), [chart])
  const chain = useMemo(() => (selected ? chainOf(positions, selected) : []), [positions, selected])
  const reports = useMemo(
    () => (selected ? positions.filter((position) => position.parentPositionId === selected) : []),
    [positions, selected],
  )
  const chainIds = useMemo(() => new Set(chain.map((position) => position.id)), [chain])
  const current = positions.find((position) => position.id === selected) ?? null

  function changeScope(value: string) {
    setLoading(true)
    setFailure(null)
    setScope(value)
  }

  /**
   * One level per click: opening adds the unit itself, so its children are drawn and its
   * grandchildren are not. Closing forgets everything under it, or the next open would restore a
   * branch three levels deep and the click would have revealed more than one level.
   */
  function toggle(unitId: string, under: string[]) {
    setExpanded((current) => {
      const next = new Set(current)

      if (next.has(unitId)) {
        next.delete(unitId)
        for (const id of under) {
          next.delete(id)
        }
      } else {
        next.add(unitId)
      }

      return next
    })
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Organigrama', 'Org chart')}</h1>
          <p className="meta">
            {t(
              'La misma estructura en tres lecturas. El modo es una forma de mirarla, no otra consulta.',
              'The same structure in three readings. The mode is a way of looking at it, not another query.',
            )}
          </p>
        </div>
      </header>

      <CatalogsNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'CHART_TOO_LARGE'
              ? t(
                  'El alcance tiene demasiadas posiciones para dibujarlo completo. Elige una unidad.',
                  'The scope has too many positions to draw in full. Choose a unit.',
                )
              : t('No se pudo leer el organigrama.', 'The org chart could not be read.')
          }
        />
      ) : null}

      <div className="form__row">
        <div className="field">
          <label className="field__label" htmlFor="alcance">
            {t('Alcance', 'Scope')}
          </label>
          <select id="alcance" className="field__input" value={scope} onChange={(event) => changeScope(event.target.value)}>
            <option value="">{t('Toda la empresa', 'The whole company')}</option>
            {units
              .filter((unit) => unit.active)
              .map((unit) => (
                <option key={unit.id} value={unit.id}>
                  {unit.code} · {unit.name}
                </option>
              ))}
          </select>
        </div>

        <div className="modes" role="tablist" aria-label={t('Modo de lectura', 'Reading mode')}>
          {modes.map((candidate) => (
            <button
              key={candidate.key}
              type="button"
              role="tab"
              aria-selected={mode === candidate.key}
              className={mode === candidate.key ? 'modes__item modes__item--active' : 'modes__item'}
              onClick={() => setMode(candidate.key)}
            >
              {candidate.label}
            </button>
          ))}
        </div>
      </div>

      <p className="mono meta" data-testid="position-count">
        {chart
          ? t(
              `${chart.totalPositions} posiciones en el alcance`,
              `${chart.totalPositions} positions in scope`,
            )
          : t('Leyendo…', 'Reading…')}
      </p>

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && chart && chart.roots.length === 0 ? (
        <div className="empty">
          <p>
            {t(
              'No hay unidades en este alcance. El organigrama se dibuja sobre la estructura de unidades y cargos.',
              'There are no units in this scope. The org chart is drawn over the unit and position structure.',
            )}
          </p>
        </div>
      ) : null}

      {!loading && chart && chart.roots.length > 0 ? (
        <div className="chart-layout">
          <div>
            {mode === 'tabla' ? (
              <TableMode positions={positions} chain={chainIds} selected={selected} onSelect={setSelected} />
            ) : null}
            {mode === 'arbol' ? (
              <TreeMode
                roots={chart.roots}
                chain={chainIds}
                selected={selected}
                onSelect={setSelected}
                onScope={changeScope}
              />
            ) : null}
            {mode === 'grafo' ? (
              <GraphMode
                units={chartUnits}
                chain={chainIds}
                selected={selected}
                expanded={expanded}
                onToggle={toggle}
                onSelect={setSelected}
              />
            ) : null}
          </div>

          <aside className="ficha" aria-live="polite">
            {current ? (
              <>
                <h2>{current.title}</h2>
                <p className="mono meta">{current.code}</p>
                <p className="meta">{current.unitName}</p>

                <h3 className="ficha__title">{t('Cadena de reporte', 'Reporting chain')}</h3>
                <ol className="ficha__chain" data-testid="chain">
                  {chain.map((position) => (
                    <li key={position.id} className={position.id === selected ? 'ficha__current' : undefined}>
                      {position.title}
                    </li>
                  ))}
                </ol>

                <h3 className="ficha__title">{t('Reportes directos', 'Direct reports')}</h3>
                {reports.length === 0 ? (
                  <p className="meta">{t('Ninguno.', 'None.')}</p>
                ) : (
                  <ul className="ficha__chain" data-testid="reports">
                    {reports.map((position) => (
                      <li key={position.id}>{position.title}</li>
                    ))}
                  </ul>
                )}

                <button type="button" className="link ficha__clear" onClick={() => setSelected(null)}>
                  {t('Quitar selección', 'Clear selection')}
                </button>
              </>
            ) : (
              <p className="meta">
                {t(
                  'Elige un cargo en cualquiera de los tres modos para ver su cadena de reporte y sus reportes directos.',
                  'Choose a position in any of the three modes to see its reporting chain and direct reports.',
                )}
              </p>
            )}
          </aside>
        </div>
      ) : null}
    </article>
  )
}

function TableMode({
  positions,
  chain,
  selected,
  onSelect,
}: {
  positions: PlacedPosition[]
  chain: Set<string>
  selected: string | null
  onSelect: (id: string) => void
}) {
  return (
    <Table>
      <caption className="visually-hidden">{t('Unidades, cargos y ocupantes', 'Units, positions and holders')}</caption>
      <thead>
        <tr>
          <th scope="col">{t('Unidad', 'Unit')}</th>
          <th scope="col">{t('Cargo', 'Position')}</th>
          <th scope="col">{t('Ocupantes', 'Holders')}</th>
          <th scope="col">{t('Plaza', 'Headcount')}</th>
        </tr>
      </thead>
      <tbody>
        {positions.map((position) => (
          <tr key={position.id} className={chain.has(position.id) ? 'row--chain' : undefined}>
            <td>{position.unitName}</td>
            <td>
              <button
                type="button"
                className="link"
                onClick={() => onSelect(position.id)}
                aria-current={position.id === selected ? 'true' : undefined}
              >
                {position.title}
              </button>
            </td>
            <td>{position.holders.map((holder) => holder.fullName).join(', ') || t('Vacante', 'Vacant')}</td>
            <td>{position.singleHeadcount ? t('Única', 'Single') : t('Varias', 'Multiple')}</td>
          </tr>
        ))}
      </tbody>
    </Table>
  )
}

function TreeMode({
  roots,
  chain,
  selected,
  onSelect,
  onScope,
}: {
  roots: ChartUnit[]
  chain: Set<string>
  selected: string | null
  onSelect: (id: string) => void
  onScope: (unitId: string) => void
}) {
  function node(unit: ChartUnit) {
    return (
      <li key={unit.id} className="tree__node">
        <div className="tree__row">
          <button type="button" className="link tree__unit" onClick={() => onScope(unit.id)}>
            {unit.name}
          </button>
          <span className="mono tree__code">{unit.code}</span>
          <span className="meta">
            {unit.positions.length} {unit.positions.length === 1 ? t('cargo', 'position') : t('cargos', 'positions')}
          </span>
          {unit.manager ? (
            <span className="meta">
              {t(`Encargado: ${unit.manager.fullName}`, `Manager: ${unit.manager.fullName}`)}
            </span>
          ) : null}
        </div>

        {unit.positions.length > 0 ? (
          <ul className="chart-positions">
            {unit.positions.map((position) => (
              <li key={position.id} className={chain.has(position.id) ? 'row--chain' : undefined}>
                <button
                  type="button"
                  className="link"
                  onClick={() => onSelect(position.id)}
                  aria-current={position.id === selected ? 'true' : undefined}
                >
                  {position.title}
                </button>
                <span className="meta">
                  {' · '}
                  {position.holders.length === 0
                    ? t('vacante', 'vacant')
                    : position.holders.map((holder) => holder.fullName).join(', ')}
                </span>
              </li>
            ))}
          </ul>
        ) : null}

        {unit.children.length > 0 ? <ul className="tree__children">{unit.children.map(node)}</ul> : null}
      </li>
    )
  }

  return <ul className="tree">{roots.map(node)}</ul>
}

interface Placed {
  id: string
  code: string
  name: string
  x: number
  y: number
  positions: ChartPosition[]
  children: Placed[]
  /** Descendants in the response that are not drawn, because this node is closed. */
  hidden: number
  open: boolean
}

const NODE_WIDTH = 176
const NODE_HEIGHT = 64
const GAP = 16
const LEVEL = 100

/** Every id under this unit: what closing it has to forget, or the next open would reveal two levels. */
function idsUnder(unit: ChartUnit): string[] {
  return unit.children.flatMap((child) => [child.id, ...idsUnder(child)])
}

/**
 * A tidy vertical layout over the units that are actually drawn: a node places its children only
 * when it is open, so the column arithmetic runs over the expanded set and not over the whole tree.
 */
function layout(roots: ChartUnit[], expanded: Set<string>): { nodes: Placed[]; width: number; height: number } {
  let cursor = 0
  let depth = 0

  function place(unit: ChartUnit, level: number): Placed {
    depth = Math.max(depth, level)
    const open = expanded.has(unit.id)
    const children = open ? unit.children.map((child) => place(child, level + 1)) : []

    let x: number
    if (children.length === 0) {
      x = cursor
      cursor += NODE_WIDTH + GAP
    } else {
      x = (children[0].x + children[children.length - 1].x) / 2
    }

    return {
      id: unit.id,
      code: unit.code,
      name: unit.name,
      x,
      y: level * LEVEL,
      positions: unit.positions,
      children,
      hidden: open ? 0 : idsUnder(unit).length,
      open,
    }
  }

  const placed = roots.map((root) => place(root, 0))

  return { nodes: placed, width: cursor, height: (depth + 1) * LEVEL }
}

/**
 * ORG-16. The graph opens with the nodes in scope and nothing else; a click reveals that node's
 * immediate children and no deeper, because a child is drawn only when its own id was clicked. The
 * count of what stays hidden is on the node, so a closed branch never looks like an empty one.
 */
function GraphMode({
  units,
  chain,
  selected,
  expanded,
  onToggle,
  onSelect,
}: {
  units: ChartUnit[]
  chain: Set<string>
  selected: string | null
  expanded: Set<string>
  onToggle: (unitId: string, under: string[]) => void
  onSelect: (id: string) => void
}) {
  const { nodes, width, height, under } = useMemo(() => {
    const ids = new Set(units.map((unit) => unit.id))
    const roots = units.filter((unit) => unit.parentId === null || !ids.has(unit.parentId))

    return {
      ...layout(roots, expanded),
      under: new Map(units.map((unit) => [unit.id, idsUnder(unit)])),
    }
  }, [units, expanded])

  const edges: { from: Placed; to: Placed }[] = []
  const flat: Placed[] = []

  const walk = (node: Placed) => {
    flat.push(node)
    for (const child of node.children) {
      edges.push({ from: node, to: child })
      walk(child)
    }
  }
  nodes.forEach(walk)

  return (
    <div className="chart">
      <p className="meta chart__hint">
        {t(
          'Cada clic sobre una unidad muestra el nivel siguiente, y nunca más de uno.',
          'Each click on a unit shows the next level, and never more than one.',
        )}
      </p>

      <svg
        className="chart__canvas"
        width={Math.max(width, NODE_WIDTH)}
        height={Math.max(height, NODE_HEIGHT)}
        role="group"
        aria-label={t(
          `Grafo del organigrama: ${flat.length} unidades visibles`,
          `Org chart graph: ${flat.length} visible units`,
        )}
      >
        {edges.map(({ from, to }) => {
          const startX = from.x + NODE_WIDTH / 2
          const startY = from.y + NODE_HEIGHT
          const endX = to.x + NODE_WIDTH / 2
          const endY = to.y
          const midY = startY + (endY - startY) / 2

          return (
            <polyline
              key={`${from.id}-${to.id}`}
              points={`${startX},${startY} ${startX},${midY} ${endX},${midY} ${endX},${endY}`}
              fill="none"
              stroke="var(--rule-strong)"
              strokeWidth="1"
            />
          )
        })}

        {flat.map((node) => {
          const highlighted = node.positions.some((position) => chain.has(position.id))
          const isCurrent = node.positions.some((position) => position.id === selected)
          const label = node.name.length > 22 ? `${node.name.slice(0, 22)}…` : node.name
          const cargos = t(
            `${node.positions.length} ${node.positions.length === 1 ? 'cargo' : 'cargos'}`,
            `${node.positions.length} ${node.positions.length === 1 ? 'position' : 'positions'}`,
          )
          const action = node.open
            ? t('Cerrar sus unidades.', 'Close its units.')
            : node.hidden > 0
              ? t(
                  `${node.hidden} unidades ocultas. Mostrar el nivel siguiente.`,
                  `${node.hidden} hidden units. Show the next level.`,
                )
              : t('Sin unidades dentro.', 'No units inside.')

          return (
            <g key={node.id}>
              <g
                role="button"
                tabIndex={0}
                aria-current={isCurrent ? 'true' : undefined}
                aria-expanded={node.hidden > 0 || node.open ? node.open : undefined}
                aria-label={`${label}, ${cargos}. ${action}`}
                className={highlighted ? 'chart__node chart__node--chain' : 'chart__node'}
                onClick={() => onToggle(node.id, under.get(node.id) ?? [])}
                onKeyDown={(event) => {
                  if (event.key === 'Enter' || event.key === ' ') {
                    event.preventDefault()
                    onToggle(node.id, under.get(node.id) ?? [])
                  }
                }}
              >
                <rect
                  x={node.x}
                  y={node.y}
                  width={NODE_WIDTH}
                  height={NODE_HEIGHT}
                  fill={node.open ? 'var(--manila-soft)' : 'var(--surface)'}
                  stroke={isCurrent ? 'var(--stamp)' : highlighted ? 'var(--folio)' : 'var(--rule-strong)'}
                  strokeWidth={highlighted ? '2' : '1'}
                />
                <text x={node.x + 10} y={node.y + 38} className="chart__label">
                  {label}
                </text>
              </g>

              {/* Painted, not read: the code, the count and the hidden count are already in the
                  node's name, and text inside a button that the name leaves out is read twice. */}
              <text
                x={node.x + 10}
                y={node.y + 18}
                className="chart__code"
                aria-hidden="true"
                pointerEvents="none"
              >
                {node.code}
              </text>
              <text
                x={node.x + NODE_WIDTH - 10}
                y={node.y + 18}
                className="chart__count"
                textAnchor="end"
                aria-hidden="true"
                pointerEvents="none"
              >
                {node.positions.length}
              </text>
              {node.hidden > 0 ? (
                <text
                  x={node.x + NODE_WIDTH - 10}
                  y={node.y + 56}
                  className="chart__hidden"
                  textAnchor="end"
                  aria-hidden="true"
                  pointerEvents="none"
                >
                  +{node.hidden}
                </text>
              ) : null}

              {/* A sibling of the node, not a button inside a button: nested controls are announced
                  once and the outer one wins, which would make this one unreachable. */}
              {node.positions.length > 0 ? (
                <g
                  role="button"
                  tabIndex={0}
                  className="chart__pick"
                  aria-label={t(`Ver cargo de ${label}`, `View position for ${label}`)}
                  onClick={() =>
                    onSelect(node.positions.find((position) => position.id === selected)?.id ?? node.positions[0].id)
                  }
                  onKeyDown={(event) => {
                    if (event.key === 'Enter' || event.key === ' ') {
                      event.preventDefault()
                      onSelect(
                        node.positions.find((position) => position.id === selected)?.id ?? node.positions[0].id,
                      )
                    }
                  }}
                >
                  <text x={node.x + 10} y={node.y + 56}>
                    {t('ver cargo', 'view position')}
                  </text>
                </g>
              ) : null}
            </g>
          )
        })}
      </svg>
    </div>
  )
}
