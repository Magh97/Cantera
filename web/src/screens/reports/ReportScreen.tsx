import { useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import {
  costPerHireReport,
  funnelReport,
  rejectionReport,
  slaReport,
  sourceReport,
  terminationReport,
  timeToFillReport,
  type CostPerHireReport,
  type FunnelReport,
  type RejectionReport,
  type ReportKey,
  type SlaReport,
  type SourceReport,
  type TerminationReport,
  type TimeToFillReport,
} from '../../api/reports'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateOnly, money } from '../../i18n/labels'

type ReportData =
  | { key: 'funnel'; data: FunnelReport }
  | { key: 'time-to-fill'; data: TimeToFillReport }
  | { key: 'cost-per-hire'; data: CostPerHireReport }
  | { key: 'sources'; data: SourceReport }
  | { key: 'sla'; data: SlaReport }
  | { key: 'rejections'; data: RejectionReport }
  | { key: 'terminations'; data: TerminationReport }

interface ReportTable {
  title: string
  columns: string[]
  numeric: boolean[]
  rows: string[][]
}

interface ReportView {
  definition: string
  summary: string
  tables: ReportTable[]
}

const reports: { key: ReportKey; label: string }[] = [
  { key: 'funnel', label: 'Embudo' },
  { key: 'time-to-fill', label: 'Tiempo de cobertura' },
  { key: 'cost-per-hire', label: 'Costo por contratación' },
  { key: 'sources', label: 'Fuentes' },
  { key: 'sla', label: 'SLA' },
  { key: 'rejections', label: 'Rechazos' },
  { key: 'terminations', label: 'Bajas' },
]

const percent = (value: number) => `${(value * 100).toFixed(1)} %`
const decimal = (value: number) => value.toFixed(1)
const count = (value: number) => value.toLocaleString('es-MX')

/**
 * T-112 and RPT-01 to RPT-07. One range for all seven reports, a tab per report, and the table the
 * export writes. Each report states its period and its definition in one line, because a number
 * without its definition is a number nobody can defend.
 */
const initialTo = localDate(new Date())
const initialFrom = shift(initialTo, -29)

export function ReportScreen() {
  const [from, setFrom] = useState(initialFrom)
  const [to, setTo] = useState(initialTo)
  const [key, setKey] = useState<ReportKey>('funnel')
  const [entry, setEntry] = useState<ReportData | null>(null)
  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    let alive = true

    load(key, from, to)
      .then((loaded) => {
        if (alive) {
          setEntry(loaded)
          setLoading(false)
          setFailure(null)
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
  }, [key, from, to])

  function choose(next: ReportKey) {
    // Clicking the tab already read must not leave the panel loading forever: the effect does not
    // run again when the key does not change.
    if (next === key) {
      return
    }

    setLoading(true)
    setKey(next)
  }

  function changeFrom(value: string) {
    setLoading(true)
    setFrom(value)
  }

  function changeTo(value: string) {
    setLoading(true)
    setTo(value)
  }

  const view = entry ? viewFor(entry) : null

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Reportes</h1>
          <p className="meta">
            Siete lecturas del mismo periodo. Cada tabla declara su periodo y su definición.
          </p>
        </div>
        <div className="row-actions">
          <Button
            variant="quiet"
            disabled={!view || loading}
            onClick={() => view && downloadCsv(`reporte-${key}.csv`, view.tables)}
          >
            Exportar lo que se ve
          </Button>
        </div>
      </header>

      <section className="panel" aria-labelledby="range-title">
        <h2 id="range-title">Periodo</h2>
        <div className="inline-fields">
          <div className="field">
            <label className="field__label" htmlFor="report-from">
              Desde
            </label>
            <input
              id="report-from"
              className="field__input"
              type="date"
              value={from}
              max={to}
              onChange={(event) => changeFrom(event.target.value)}
            />
          </div>
          <div className="field">
            <label className="field__label" htmlFor="report-to">
              Hasta
            </label>
            <input
              id="report-to"
              className="field__input"
              type="date"
              value={to}
              min={from}
              onChange={(event) => changeTo(event.target.value)}
            />
          </div>
        </div>
      </section>

      <div className="tabs" role="tablist" aria-label="Reportes">
        {reports.map((report) => (
          <button
            key={report.key}
            type="button"
            role="tab"
            aria-selected={key === report.key}
            className={key === report.key ? 'tabs__item tabs__item--active' : 'tabs__item'}
            onClick={() => choose(report.key)}
          >
            {report.label}
          </button>
        ))}
      </div>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'VALIDATION_FAILED'
              ? failure.message
              : 'No se pudo leer el reporte.'
          }
        />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && view && entry ? (
        <section className="panel" aria-live="polite">
          <h2>{reports.find((report) => report.key === key)?.label}</h2>
          <p className="meta">
            {dateOnly(entry.data.from)} a {dateOnly(entry.data.to)} · {view.definition}
          </p>
          <p className="meta">{view.summary}</p>

          {view.tables.map((table) => (
            <div key={table.title}>
              <h3>{table.title}</h3>
              <table className="table">
                <thead>
                  <tr>
                    {table.columns.map((column, index) => (
                      <th scope="col" key={column} className={table.numeric[index] ? 'table__number' : undefined}>
                        {column}
                      </th>
                    ))}
                  </tr>
                </thead>
                <tbody>
                  {table.rows.length === 0 ? (
                    <tr>
                      <td colSpan={table.columns.length} className="meta">
                        Este periodo no tiene filas para el reporte; amplía el rango o elige otro.
                      </td>
                    </tr>
                  ) : (
                    table.rows.map((row, rowIndex) => (
                      <tr key={`${table.title}-${rowIndex}`}>
                        {row.map((cell, index) => (
                          <td
                            key={`${table.title}-${rowIndex}-${index}`}
                            className={table.numeric[index] ? 'mono table__number' : undefined}
                          >
                            {cell}
                          </td>
                        ))}
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          ))}
        </section>
      ) : null}
    </article>
  )
}

async function load(key: ReportKey, from: string, to: string): Promise<ReportData> {
  const range = { from, to }
  const token = currentToken()

  switch (key) {
    case 'funnel':
      return { key, data: await funnelReport(token, range) }
    case 'time-to-fill':
      return { key, data: await timeToFillReport(token, range) }
    case 'cost-per-hire':
      return { key, data: await costPerHireReport(token, range) }
    case 'sources':
      return { key, data: await sourceReport(token, range) }
    case 'sla':
      return { key, data: await slaReport(token, range) }
    case 'rejections':
      return { key, data: await rejectionReport(token, range) }
    default:
      return { key, data: await terminationReport(token, range) }
  }
}

function viewFor(entry: ReportData): ReportView {
  switch (entry.key) {
    case 'funnel':
      return {
        definition: 'Postulaciones creadas en el rango, por etapa alcanzada; la conversión es contra la etapa anterior.',
        summary: `${count(entry.data.total)} postulaciones en el embudo.`,
        tables: [
          {
            title: 'Embudo',
            columns: ['Etapa', 'Postulaciones', 'Conversión'],
            numeric: [false, true, true],
            rows: entry.data.stages.map((stage) => [
              stage.stageName,
              count(stage.count),
              stage.conversion === null ? '—' : percent(stage.conversion),
            ]),
          },
        ],
      }
    case 'time-to-fill':
      return {
        definition: 'Días hábiles de la aprobación de la solicitud al contrato registrado, por vacante.',
        summary: `${count(entry.data.hires)} contrataciones · promedio ${decimal(entry.data.averageBusinessDays)} días hábiles.`,
        tables: [
          {
            title: 'Tiempo de cobertura',
            columns: ['Vacante', 'Contrataciones', 'Días hábiles (promedio)'],
            numeric: [false, true, true],
            rows: entry.data.vacancies.map((row) => [
              row.vacancyTitle,
              count(row.hires),
              decimal(row.averageBusinessDays),
            ]),
          },
        ],
      }
    case 'cost-per-hire':
      return {
        definition: 'Costo de publicación de la vacante entre sus contrataciones del rango.',
        summary: `${count(entry.data.hires)} contrataciones · ${money(entry.data.totalCost)} de costo · ${money(entry.data.costPerHire)} por contratación.`,
        tables: [
          {
            title: 'Costo por contratación',
            columns: ['Vacante', 'Contrataciones', 'Costo', 'Costo por contratación'],
            numeric: [false, true, true, true],
            rows: entry.data.vacancies.map((row) => [
              row.vacancyTitle,
              count(row.hires),
              money(row.cost),
              money(row.costPerHire),
            ]),
          },
        ],
      }
    case 'sources':
      return {
        definition: 'Postulaciones creadas en el rango por canal, con entrevistas y contrataciones.',
        summary: `${count(entry.data.applications)} postulaciones repartidas por canal.`,
        tables: [
          {
            title: 'Fuentes',
            columns: ['Canal', 'Postulaciones', 'Entrevistas', 'Contrataciones', 'Tasa de contratación'],
            numeric: [false, true, true, true, true],
            rows: entry.data.sources.map((row) => [
              row.channelName,
              count(row.applications),
              count(row.interviews),
              count(row.hires),
              percent(row.hireRate),
            ]),
          },
        ],
      }
    case 'sla':
      return {
        definition: 'Estancias que terminaron en el rango: mediana de días hábiles contra el objetivo; vencidas son las activas que ya lo pasaron.',
        summary: `${count(entry.data.overdue)} postulaciones vencidas hoy.`,
        tables: [
          {
            title: 'Cumplimiento por etapa',
            columns: ['Etapa', 'Objetivo (días)', 'Mediana (días)', 'Dentro del objetivo', 'Vencidas'],
            numeric: [false, true, true, true, true],
            rows: entry.data.stages.map((row) => [
              row.stageName,
              count(row.targetDays),
              decimal(row.medianActualDays),
              `${count(row.withinTarget)} de ${count(row.applications)} (${percent(row.withinRate)})`,
              count(row.overdue),
            ]),
          },
        ],
      }
    case 'rejections':
      return {
        definition: 'Rechazos del rango por motivo y etapa de salida.',
        summary: `${count(entry.data.total)} rechazos en el periodo.`,
        tables: [
          {
            title: 'Rechazos',
            columns: ['Motivo', 'Etapa', 'Casos'],
            numeric: [false, false, true],
            rows: entry.data.rejections.map((row) => [row.reasonName, row.stageName, count(row.count)]),
          },
        ],
      }
    default:
      return {
        definition: 'Bajas del periodo por tipo, unidad y mes.',
        summary: `${count(entry.data.total)} bajas · ${count(entry.data.voluntary)} voluntarias · ${count(entry.data.involuntary)} involuntarias.`,
        tables: [
          {
            title: 'Por unidad',
            columns: ['Unidad', 'Voluntarias', 'Involuntarias', 'Total'],
            numeric: [false, true, true, true],
            rows: entry.data.units.map((row) => [
              row.unitName,
              count(row.voluntary),
              count(row.involuntary),
              count(row.total),
            ]),
          },
          {
            title: 'Por mes',
            columns: ['Mes', 'Voluntarias', 'Involuntarias', 'Total'],
            numeric: [false, true, true, true],
            rows: entry.data.months.map((row) => [
              row.month,
              count(row.voluntary),
              count(row.involuntary),
              count(row.total),
            ]),
          },
        ],
      }
  }
}

function downloadCsv(fileName: string, tables: ReportTable[]) {
  const lines: string[] = []

  for (const table of tables) {
    lines.push(table.title)
    lines.push(table.columns.map(escape).join(','))

    for (const row of table.rows) {
      lines.push(row.map(escape).join(','))
    }

    lines.push('')
  }

  const blob = new Blob([`\uFEFF${lines.join('\n')}`], { type: 'text/csv;charset=utf-8' })
  const url = URL.createObjectURL(blob)
  const anchor = document.createElement('a')
  anchor.href = url
  anchor.download = fileName
  anchor.click()
  URL.revokeObjectURL(url)
}

function escape(value: string): string {
  return /[",\n]/.test(value) ? `"${value.replace(/"/g, '""')}"` : value
}

function localDate(date: Date): string {
  const pad = (part: number) => String(part).padStart(2, '0')
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`
}

function shift(value: string, days: number): string {
  const [year, month, day] = value.split('-').map(Number)
  const date = new Date(year, month - 1, day)
  date.setDate(date.getDate() + days)
  return localDate(date)
}
