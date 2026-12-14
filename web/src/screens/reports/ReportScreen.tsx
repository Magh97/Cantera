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
import { Table } from '../../components/Table'
import { dateOnly, money } from '../../i18n/labels'
import { t } from '../../i18n/language'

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
  { key: 'funnel', label: t('Embudo', 'Funnel') },
  { key: 'time-to-fill', label: t('Tiempo de cobertura', 'Time to fill') },
  { key: 'cost-per-hire', label: t('Costo por contratación', 'Cost per hire') },
  { key: 'sources', label: t('Fuentes', 'Sources') },
  { key: 'sla', label: t('SLA', 'SLA') },
  { key: 'rejections', label: t('Rechazos', 'Rejections') },
  { key: 'terminations', label: t('Bajas', 'Terminations') },
]

// The API omits a null conversion, so the guard covers null, undefined and a non-finite number.
const percent = (value: number | null | undefined) =>
  value === null || value === undefined || !Number.isFinite(value) ? '—' : `${(value * 100).toFixed(1)} %`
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
          <h1>{t('Reportes', 'Reports')}</h1>
          <p className="meta">
            {t('Siete lecturas del mismo periodo. Cada tabla declara su periodo y su definición.', 'Seven readings of the same period. Each table states its period and its definition.')}
          </p>
        </div>
        <div className="row-actions">
          <Button
            variant="quiet"
            disabled={!view || loading}
            onClick={() => view && downloadCsv(`reporte-${key}.csv`, view.tables)}
          >
            {t('Exportar lo que se ve', 'Export what you see')}
          </Button>
        </div>
      </header>

      <section className="panel" aria-labelledby="range-title">
        <h2 id="range-title">{t('Periodo', 'Period')}</h2>
        <div className="inline-fields">
          <div className="field">
            <label className="field__label" htmlFor="report-from">
              {t('Desde', 'From')}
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
              {t('Hasta', 'To')}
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

      <div className="tabs" role="tablist" aria-label={t('Reportes', 'Reports')}>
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
              : t('No se pudo leer el reporte.', 'The report could not be read.')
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
            {dateOnly(entry.data.from)} {t('a', 'to')} {dateOnly(entry.data.to)} · {view.definition}
          </p>
          <p className="meta">{view.summary}</p>

          {view.tables.map((table) => (
            <div key={table.title}>
              <h3>{table.title}</h3>
              <Table>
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
                        {t('Este periodo no tiene filas para el reporte; amplía el rango o elige otro.', 'This period has no rows for the report; widen the range or choose another.')}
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
              </Table>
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
        definition: t('Postulaciones creadas en el rango, por etapa alcanzada; la conversión es contra la etapa anterior.', 'Applications created in the range, by stage reached; conversion is measured against the previous stage.'),
        summary: t(`${count(entry.data.total)} postulaciones en el embudo.`, `${count(entry.data.total)} applications in the funnel.`),
        tables: [
          {
            title: t('Embudo', 'Funnel'),
            columns: [t('Etapa', 'Stage'), t('Postulaciones', 'Applications'), t('Conversión', 'Conversion')],
            numeric: [false, true, true],
            rows: entry.data.stages.map((stage) => [
              stage.stageName,
              count(stage.count),
              percent(stage.conversion),
            ]),
          },
        ],
      }
    case 'time-to-fill':
      return {
        definition: t('Días hábiles de la aprobación de la solicitud al contrato registrado, por vacante.', 'Business days from request approval to registered contract, per vacancy.'),
        summary: t(`${count(entry.data.hires)} contrataciones · promedio ${decimal(entry.data.averageBusinessDays)} días hábiles.`, `${count(entry.data.hires)} hires · average of ${decimal(entry.data.averageBusinessDays)} business days.`),
        tables: [
          {
            title: t('Tiempo de cobertura', 'Time to fill'),
            columns: [t('Vacante', 'Vacancy'), t('Contrataciones', 'Hires'), t('Días hábiles (promedio)', 'Business days (average)')],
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
        definition: t('Costo de publicación de la vacante entre sus contrataciones del rango.', 'Publication cost of the vacancy divided by its hires in the range.'),
        summary: t(`${count(entry.data.hires)} contrataciones · ${money(entry.data.totalCost)} de costo · ${money(entry.data.costPerHire)} por contratación.`, `${count(entry.data.hires)} hires · ${money(entry.data.totalCost)} in cost · ${money(entry.data.costPerHire)} per hire.`),
        tables: [
          {
            title: t('Costo por contratación', 'Cost per hire'),
            columns: [t('Vacante', 'Vacancy'), t('Contrataciones', 'Hires'), t('Costo', 'Cost'), t('Costo por contratación', 'Cost per hire')],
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
        definition: t('Postulaciones creadas en el rango por canal, con entrevistas y contrataciones.', 'Applications created in the range by channel, with interviews and hires.'),
        summary: t(`${count(entry.data.applications)} postulaciones repartidas por canal.`, `${count(entry.data.applications)} applications spread across channels.`),
        tables: [
          {
            title: t('Fuentes', 'Sources'),
            columns: [t('Canal', 'Channel'), t('Postulaciones', 'Applications'), t('Entrevistas', 'Interviews'), t('Contrataciones', 'Hires'), t('Tasa de contratación', 'Hire rate')],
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
        definition: t('Estancias que terminaron en el rango: mediana de días hábiles contra el objetivo; vencidas son las activas que ya lo pasaron.', 'Stays that ended in the range: median business days against the target; overdue are the active ones that already passed it.'),
        summary: t(`${count(entry.data.overdue)} postulaciones vencidas hoy.`, `${count(entry.data.overdue)} applications overdue today.`),
        tables: [
          {
            title: t('Cumplimiento por etapa', 'Compliance by stage'),
            columns: [t('Etapa', 'Stage'), t('Objetivo (días)', 'Target (days)'), t('Mediana (días)', 'Median (days)'), t('Dentro del objetivo', 'Within target'), t('Vencidas', 'Overdue')],
            numeric: [false, true, true, true, true],
            rows: entry.data.stages.map((row) => [
              row.stageName,
              count(row.targetDays),
              decimal(row.medianActualDays),
              t(`${count(row.withinTarget)} de ${count(row.applications)} (${percent(row.withinRate)})`, `${count(row.withinTarget)} of ${count(row.applications)} (${percent(row.withinRate)})`),
              count(row.overdue),
            ]),
          },
        ],
      }
    case 'rejections':
      return {
        definition: t('Rechazos del rango por motivo y etapa de salida.', 'Rejections in the range by reason and exit stage.'),
        summary: t(`${count(entry.data.total)} rechazos en el periodo.`, `${count(entry.data.total)} rejections in the period.`),
        tables: [
          {
            title: t('Rechazos', 'Rejections'),
            columns: [t('Motivo', 'Reason'), t('Etapa', 'Stage'), t('Casos', 'Cases')],
            numeric: [false, false, true],
            rows: entry.data.rejections.map((row) => [row.reasonName, row.stageName, count(row.count)]),
          },
        ],
      }
    default:
      return {
        definition: t('Bajas del periodo por tipo, unidad y mes.', 'Terminations in the period by type, unit and month.'),
        summary: t(`${count(entry.data.total)} bajas · ${count(entry.data.voluntary)} voluntarias · ${count(entry.data.involuntary)} involuntarias.`, `${count(entry.data.total)} terminations · ${count(entry.data.voluntary)} voluntary · ${count(entry.data.involuntary)} involuntary.`),
        tables: [
          {
            title: t('Por unidad', 'By unit'),
            columns: [t('Unidad', 'Unit'), t('Voluntarias', 'Voluntary'), t('Involuntarias', 'Involuntary'), t('Total', 'Total')],
            numeric: [false, true, true, true],
            rows: entry.data.units.map((row) => [
              row.unitName,
              count(row.voluntary),
              count(row.involuntary),
              count(row.total),
            ]),
          },
          {
            title: t('Por mes', 'By month'),
            columns: [t('Mes', 'Month'), t('Voluntarias', 'Voluntary'), t('Involuntarias', 'Involuntary'), t('Total', 'Total')],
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
