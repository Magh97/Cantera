import { useEffect, useMemo, useState } from 'react'
import { ApiFailure } from '../../api/client'
import { listUnits, loadChart, type Chart, type ChartUnit, type OrgUnit } from '../../api/org'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'
import { CatalogsNav } from '../catalogs/CatalogsNav'

type Mode = 'tabla' | 'arbol' | 'grafo'

const modes: { key: Mode; label: string }[] = [
  { key: 'tabla', label: 'Tabla' },
  { key: 'arbol', label: 'Árbol' },
  { key: 'grafo', label: 'Grafo' },
]

function flatten(units: ChartUnit[], depth = 0): { unit: ChartUnit; depth: number }[] {
  return units.flatMap((unit) => [{ unit, depth }, ...flatten(unit.children, depth + 1)])
}

/**
 * ORG-14 and NFR-1.7. One request feeds the three modes: switching mode is a change of view state,
 * not a reload, so the count in the header is the same number the table draws and the graph counts.
 */
export function ChartScreen() {
  const [units, setUnits] = useState<OrgUnit[]>([])
  const [chart, setChart] = useState<Chart | null>(null)
  const [unitId, setUnitId] = useState('')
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

    loadChart(currentToken(), unitId || undefined)
      .then((loaded) => {
        if (alive) {
          setChart(loaded)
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
  }, [unitId])

  const nodes = useMemo(() => (chart ? flatten(chart.roots) : []), [chart])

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
          <select
            id="alcance"
            className="field__input"
            value={unitId}
            onChange={(event) => {
              setLoading(true)
              setFailure(null)
              setUnitId(event.target.value)
            }}
          >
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

      {!loading && chart && chart.roots.length > 0 && mode === 'tabla' ? <TableMode chart={chart} /> : null}
      {!loading && chart && chart.roots.length > 0 && mode === 'arbol' ? <TreeMode chart={chart} /> : null}
      {!loading && chart && chart.roots.length > 0 && mode === 'grafo' ? <GraphMode nodes={nodes} /> : null}
    </article>
  )
}

function TableMode({ chart }: { chart: Chart }) {
  const rows = flatten(chart.roots).flatMap(({ unit }) =>
    unit.positions.map((position) => ({ unit, position })),
  )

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
        {rows.map(({ unit, position }) => (
          <tr key={position.id}>
            <td>{unit.name}</td>
            <td>{position.title}</td>
            <td>{position.holders.map((holder) => holder.fullName).join(', ') || 'Vacante'}</td>
            <td>{position.singleHeadcount ? 'Única' : 'Varias'}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

function TreeMode({ chart }: { chart: Chart }) {
  function node(unit: ChartUnit, depth: number) {
    return (
      <li key={unit.id} className="tree__node" style={{ marginLeft: depth === 0 ? 0 : undefined }}>
        <div className="tree__row">
          <span className="mono tree__code">{unit.code}</span>
          <span>{unit.name}</span>
          <span className="meta">
            {unit.positions.length} {unit.positions.length === 1 ? 'cargo' : 'cargos'}
          </span>
        </div>
        {unit.positions.length > 0 ? (
          <ul className="chart-positions">
            {unit.positions.map((position) => (
              <li key={position.id}>
                <span className="mono">{position.code}</span> {position.title}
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
        {unit.children.length > 0 ? (
          <ul className="tree__children">{unit.children.map((child) => node(child, depth + 1))}</ul>
        ) : null}
      </li>
    )
  }

  return (
    <ul className="tree">
      {chart.roots.map((root) => node(root, 0))}
    </ul>
  )
}

interface Placed {
  id: string
  code: string
  name: string
  x: number
  y: number
  positions: number
  children: Placed[]
}

const NODE_WIDTH = 168
const NODE_HEIGHT = 44
const GAP = 16
const LEVEL = 84

/**
 * A tidy vertical layout: a leaf takes one column, a parent takes the sum of its children's
 * columns and sits centred above them. Edges are orthogonal, 1 px, never curved — the design
 * system asks for straight lines and there is no reason for a chart to disagree.
 */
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

    return {
      id: unit.id,
      code: unit.code,
      name: unit.name,
      x,
      y: level * LEVEL,
      positions: unit.positions.length,
      children,
    }
  }

  const placed = roots.map((root) => place(root, 0))

  return {
    nodes: placed,
    width: cursor,
    height: (depth + 1) * LEVEL,
  }
}

function GraphMode({ nodes }: { nodes: { unit: ChartUnit; depth: number }[] }) {
  const { nodes: roots, width, height } = useMemo(() => layout(nodes.filter((node) => node.depth === 0).map((node) => node.unit)), [nodes])

  const edges: { from: Placed; to: Placed }[] = []
  const walk = (node: Placed) => {
    for (const child of node.children) {
      edges.push({ from: node, to: child })
      walk(child)
    }
  }
  roots.forEach(walk)

  const flat: Placed[] = []
  const collect = (node: Placed) => {
    flat.push(node)
    node.children.forEach(collect)
  }
  roots.forEach(collect)

  return (
    <div className="chart">
      <svg
        className="chart__canvas"
        width={Math.max(width, NODE_WIDTH)}
        height={Math.max(height, NODE_HEIGHT)}
        role="img"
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

        {flat.map((node) => (
          <g key={node.id}>
            <rect
              x={node.x}
              y={node.y}
              width={NODE_WIDTH}
              height={NODE_HEIGHT}
              fill="var(--surface)"
              stroke="var(--rule-strong)"
              strokeWidth="1"
            />
            <text x={node.x + 10} y={node.y + 18} className="chart__code">
              {node.code}
            </text>
            <text x={node.x + 10} y={node.y + 34} className="chart__label">
              {node.name.length > 22 ? `${node.name.slice(0, 22)}…` : node.name}
            </text>
            <text x={node.x + NODE_WIDTH - 10} y={node.y + 18} className="chart__count" textAnchor="end">
              {node.positions}
            </text>
          </g>
        ))}
      </svg>
    </div>
  )
}
