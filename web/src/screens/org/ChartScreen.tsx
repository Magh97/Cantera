import { useEffect, useMemo, useState } from 'react'
import { ApiFailure } from '../../api/client'
import { listUnits, loadChart, type Chart, type ChartPosition, type ChartUnit, type OrgUnit } from '../../api/org'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { CatalogsNav } from '../catalogs/CatalogsNav'

type Mode = 'tabla' | 'arbol' | 'grafo'

const modes: { key: Mode; label: string }[] = [
  { key: 'tabla', label: 'Tabla' },
  { key: 'arbol', label: 'Árbol' },
  { key: 'grafo', label: 'Grafo' },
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

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Organigrama</h1>
          <p className="meta">
            La misma estructura en tres lecturas. El modo es una forma de mirarla, no otra consulta.
          </p>
        </div>
      </header>

      <CatalogsNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'CHART_TOO_LARGE'
              ? 'El alcance tiene demasiadas posiciones para dibujarlo completo. Elige una unidad.'
              : 'No se pudo leer el organigrama.'
          }
        />
      ) : null}

      <div className="form__row">
        <div className="field">
          <label className="field__label" htmlFor="alcance">
            Alcance
          </label>
          <select id="alcance" className="field__input" value={scope} onChange={(event) => changeScope(event.target.value)}>
            <option value="">Toda la empresa</option>
            {units
              .filter((unit) => unit.active)
              .map((unit) => (
                <option key={unit.id} value={unit.id}>
                  {unit.code} · {unit.name}
                </option>
              ))}
          </select>
        </div>

        <div className="modes" role="tablist" aria-label="Modo de lectura">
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
        {chart ? `${chart.totalPositions} posiciones en el alcance` : 'Leyendo…'}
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
            No hay unidades en este alcance. El organigrama se dibuja sobre la estructura de unidades
            y cargos.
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
                onSelect={setSelected}
                onScope={changeScope}
              />
            ) : null}
          </div>

          <aside className="ficha" aria-live="polite">
            {current ? (
              <>
                <h2>{current.title}</h2>
                <p className="mono meta">{current.code}</p>
                <p className="meta">{current.unitName}</p>

                <h3 className="ficha__title">Cadena de reporte</h3>
                <ol className="ficha__chain" data-testid="chain">
                  {chain.map((position) => (
                    <li key={position.id} className={position.id === selected ? 'ficha__current' : undefined}>
                      {position.title}
                    </li>
                  ))}
                </ol>

                <h3 className="ficha__title">Reportes directos</h3>
                {reports.length === 0 ? (
                  <p className="meta">Ninguno.</p>
                ) : (
                  <ul className="ficha__chain" data-testid="reports">
                    {reports.map((position) => (
                      <li key={position.id}>{position.title}</li>
                    ))}
                  </ul>
                )}

                <button type="button" className="link ficha__clear" onClick={() => setSelected(null)}>
                  Quitar selección
                </button>
              </>
            ) : (
              <p className="meta">
                Elige un cargo en cualquiera de los tres modos para ver su cadena de reporte y sus
                reportes directos.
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
    <table className="table">
      <caption className="visually-hidden">Unidades, cargos y ocupantes</caption>
      <thead>
        <tr>
          <th scope="col">Unidad</th>
          <th scope="col">Cargo</th>
          <th scope="col">Ocupantes</th>
          <th scope="col">Plaza</th>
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
            <td>{position.holders.map((holder) => holder.fullName).join(', ') || 'Vacante'}</td>
            <td>{position.singleHeadcount ? 'Única' : 'Varias'}</td>
          </tr>
        ))}
      </tbody>
    </table>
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
            {unit.positions.length} {unit.positions.length === 1 ? 'cargo' : 'cargos'}
          </span>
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
                    ? 'vacante'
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
}

const NODE_WIDTH = 176
const NODE_HEIGHT = 64
const GAP = 16
const LEVEL = 100

function layout(roots: ChartUnit[]): { nodes: Placed[]; width: number; height: number } {
  let cursor = 0
  let depth = 0

  function place(unit: ChartUnit, level: number): Placed {
    depth = Math.max(depth, level)
    const children = unit.children.map((child) => place(child, level + 1))

    let x: number
    if (children.length === 0) {
      x = cursor
      cursor += NODE_WIDTH + GAP
    } else {
      x = (children[0].x + children[children.length - 1].x) / 2
    }

    return { id: unit.id, code: unit.code, name: unit.name, x, y: level * LEVEL, positions: unit.positions, children }
  }

  const placed = roots.map((root) => place(root, 0))

  return { nodes: placed, width: cursor, height: (depth + 1) * LEVEL }
}

function GraphMode({
  units,
  chain,
  selected,
  onSelect,
  onScope,
}: {
  units: ChartUnit[]
  chain: Set<string>
  selected: string | null
  onSelect: (id: string) => void
  onScope: (unitId: string) => void
}) {
  const { nodes, width, height } = useMemo(() => layout(units.filter((unit) => unit.parentId === null || !units.some((candidate) => candidate.id === unit.parentId))), [units])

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
      <svg
        className="chart__canvas"
        width={Math.max(width, NODE_WIDTH)}
        height={Math.max(height, NODE_HEIGHT)}
        role="group"
        aria-label={`Grafo del organigrama: ${flat.length} unidades`}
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
          const cargos = `${node.positions.length} ${node.positions.length === 1 ? 'cargo' : 'cargos'}`

          return (
            <g key={node.id}>
              <g
                role="button"
                tabIndex={0}
                aria-current={isCurrent ? 'true' : undefined}
                aria-label={`${label}, ${cargos}. Abrir esta unidad.`}
                className={highlighted ? 'chart__node chart__node--chain' : 'chart__node'}
                onClick={() => onScope(node.id)}
                onKeyDown={(event) => {
                  if (event.key === 'Enter' || event.key === ' ') {
                    event.preventDefault()
                    onScope(node.id)
                  }
                }}
              >
                <rect
                  x={node.x}
                  y={node.y}
                  width={NODE_WIDTH}
                  height={NODE_HEIGHT}
                  fill="var(--surface)"
                  stroke={isCurrent ? 'var(--stamp)' : highlighted ? 'var(--folio)' : 'var(--rule-strong)'}
                  strokeWidth={highlighted ? '2' : '1'}
                />
                <text x={node.x + 10} y={node.y + 38} className="chart__label">
                  {label}
                </text>
              </g>

              {/* Painted, not read: the code and the count are already in the node's name, and text
                  inside a button that the name leaves out is text read twice. */}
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

              {/* A sibling of the node, not a button inside a button: nested controls are announced
                  once and the outer one wins, which would make this one unreachable. */}
              {node.positions.length > 0 ? (
                <g
                  role="button"
                  tabIndex={0}
                  className="chart__pick"
                  aria-label={`Ver cargo de ${label}`}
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
                    ver cargo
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
