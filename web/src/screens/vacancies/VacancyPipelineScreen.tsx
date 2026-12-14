import { useEffect, useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import {
  getVacancyPipeline,
  moveApplication,
  rejectApplications,
  type BulkRejectResult,
  type PipelineCard,
  type PipelineColumn,
  type VacancyPipeline,
} from '../../api/pipeline'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import {
  allowedStagesFrom,
  rejectionReasons,
  screeningResult as screeningLabel,
  stageLabel,
} from '../../i18n/labels'
import { t } from '../../i18n/language'
import { ScreeningDialog } from '../candidates/ScreeningDialog'

/**
 * UI.md section 9, `Vacancy pipeline`. The board reads its columns and counts from the API, offers
 * only the moves the transition table declares, and rejects a selection with one reason and a
 * per-row report. Drag and the select do the same thing; the select is the keyboard path.
 */
export function VacancyPipelineScreen() {
  const { id } = useParams()
  const [params] = useSearchParams()
  const [pipeline, setPipeline] = useState<VacancyPipeline | null>(null)
  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [reload, setReload] = useState(0)
  const [targets, setTargets] = useState<Record<string, string>>({})
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [reason, setReason] = useState('')
  const [report, setReport] = useState<BulkRejectResult | null>(null)
  const [dragging, setDragging] = useState<{ id: string; fromKey: string } | null>(null)
  const [screening, setScreening] = useState<{ applicationId: string; candidateName: string } | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let alive = true

    if (!id) {
      return
    }

    getVacancyPipeline(currentToken(), id)
      .then((loaded) => {
        if (alive) {
          setPipeline(loaded)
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
  }, [id, reload])

  function refresh() {
    setReload((count) => count + 1)
    setReport(null)
  }

  async function move(applicationId: string, toStageId: string) {
    if (!id || !toStageId) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      await moveApplication(currentToken(), applicationId, toStageId)
      setTargets((current) => ({ ...current, [applicationId]: '' }))
      refresh()
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function rejectSelection() {
    if (selected.size === 0 || reason.length === 0) {
      setFailure(
        new ApiFailure({
          code: 'REJECTION_REASON_REQUIRED',
          message: t('Elige un motivo y al menos un prospecto.', 'Choose a reason and at least one prospect.'),
          field: 'reasonCode',
          correlationId: '',
        }),
      )
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      const result = await rejectApplications(currentToken(), [...selected], reason)
      setReport(result)
      setSelected(new Set())
      setReload((count) => count + 1)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  function toggleSelected(applicationId: string) {
    setSelected((current) => {
      const next = new Set(current)
      if (next.has(applicationId)) {
        next.delete(applicationId)
      } else {
        next.add(applicationId)
      }
      return next
    })
  }

  const columns = pipeline?.stages ?? []

  // The vacancy list links a stage chip to this board with ?etapa=<key>: one stage, one column.
  // An unknown key is ignored rather than showing an empty board.
  const focused = columns.find((column) => column.key === params.get('etapa')) ?? null
  const focusedLabel = focused ? stageLabel(focused.key, focused.name) : null
  const visibleColumns = focused ? [focused] : columns

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{pipeline ? t(`Embudo · ${pipeline.vacancyTitle}`, `Pipeline · ${pipeline.vacancyTitle}`) : t('Embudo de la vacante', 'Vacancy pipeline')}</h1>
          <p className="meta">
            {pipeline
              ? t(
                  `${pipeline.activeCount} prospectos activos${
                    pipeline.overdueCount > 0 ? ` · ${pipeline.overdueCount} vencidos` : ''
                  }`,
                  `${pipeline.activeCount} active prospects${
                    pipeline.overdueCount > 0 ? ` · ${pipeline.overdueCount} overdue` : ''
                  }`,
                )
              : t('Leyendo la vacante…', 'Reading the vacancy…')}
          </p>
        </div>
        <div className="row-actions">
          {id ? (
            <Link className="link" to={`/vacantes/${id}`}>
              {t('Ver la vacante', 'View the vacancy')}
            </Link>
          ) : null}
          {id ? (
            <Link className="link" to={`/vacantes/${id}/cuestionario`}>
              {t('Ver el cuestionario', 'View the questionnaire')}
            </Link>
          ) : null}
          {id ? (
            <Link className="link" to={`/vacantes/${id}/finalistas`}>
              {t('Ver finalistas', 'View finalists')}
            </Link>
          ) : null}
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'STAGE_TRANSITION_INVALID'
              ? failure.message
              : failure.code === 'REJECTION_REASON_REQUIRED'
                ? failure.message
                : t('No se pudo leer o mover el embudo.', 'The pipeline could not be read or moved.')
          }
        />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && pipeline ? (
        <div className="board__toolbar panel">
          <div className="field">
            <label className="field__label" htmlFor="bulk-reason">
              {t('Motivo para rechazar la selección', 'Reason to reject the selection')}
            </label>
            <select
              id="bulk-reason"
              className="field__input"
              value={reason}
              onChange={(event) => setReason(event.target.value)}
            >
              <option value="">{t('Elige un motivo', 'Choose a reason')}</option>
              {rejectionReasons.map((option) => (
                <option key={option.key} value={option.key}>
                  {option.label}
                </option>
              ))}
            </select>
          </div>
          <Button loading={busy} disabled={selected.size === 0 || reason.length === 0} onClick={() => void rejectSelection()}>
            {t('Rechazar', 'Reject')} {selected.size > 0 ? `(${selected.size})` : t('selección', 'selection')}
          </Button>
        </div>
      ) : null}

      {report ? (
        <section className="panel">
          <p>
            {t(
              `${report.rejected} rechazada${report.rejected === 1 ? '' : 's'}`,
              `${report.rejected} rejected`,
            )}
            {report.failed > 0 ? ` · ${report.failed} ${t('con error', 'failed')}` : ''}.
          </p>
          {report.failed > 0 ? (
            <ul>
              {report.rows
                .filter((row) => !row.rejected)
                .map((row) => (
                  <li key={row.applicationId}>
                    {row.errorCode ?? 'ERROR'} · {row.errorMessage ?? t('Sin detalle', 'No detail')}
                  </li>
                ))}
            </ul>
          ) : null}
        </section>
      ) : null}

      {!loading && pipeline && focused && id ? (
        <p className="meta">
          {t(`Mostrando solo la etapa ${focusedLabel}.`, `Showing only the ${focusedLabel} stage.`)}{' '}
          <Link className="link" to={`/vacantes/${id}/embudo`}>
            {t('Ver todo el embudo', 'View the whole pipeline')}
          </Link>
        </p>
      ) : null}

      {!loading && pipeline ? (
        <div className="board" aria-label={t('Embudo por etapa', 'Pipeline by stage')}>
          {visibleColumns.map((column) => (
            <PipelineColumnView
              key={column.stageId}
              column={column}
              columns={columns}
              dragging={dragging}
              targets={targets}
              selected={selected}
              busy={busy}
              onDragStart={(card) => setDragging({ id: card.applicationId, fromKey: column.key })}
              onDragEnd={() => setDragging(null)}
              onDrop={(applicationId) => {
                if (dragging) {
                  void move(applicationId, column.stageId)
                  setDragging(null)
                }
              }}
              onTarget={(applicationId, stageId) =>
                setTargets((current) => ({ ...current, [applicationId]: stageId }))
              }
              onMove={(applicationId) => void move(applicationId, targets[applicationId] ?? '')}
              onToggle={toggleSelected}
              onScreen={(card) => setScreening({ applicationId: card.applicationId, candidateName: card.candidateName })}
            />
          ))}
        </div>
      ) : null}

      {screening && id ? (
        <ScreeningDialog
          applicationId={screening.applicationId}
          vacancyId={id}
          candidateName={screening.candidateName}
          onClose={() => setScreening(null)}
          onScreened={refresh}
        />
      ) : null}
    </article>
  )
}

function PipelineColumnView({
  column,
  columns,
  dragging,
  targets,
  selected,
  busy,
  onDragStart,
  onDragEnd,
  onDrop,
  onTarget,
  onMove,
  onToggle,
  onScreen,
}: {
  column: PipelineColumn
  columns: PipelineColumn[]
  dragging: { id: string; fromKey: string } | null
  targets: Record<string, string>
  selected: Set<string>
  busy: boolean
  onDragStart: (card: PipelineCard) => void
  onDragEnd: () => void
  onDrop: (applicationId: string) => void
  onTarget: (applicationId: string, stageId: string) => void
  onMove: (applicationId: string) => void
  onToggle: (applicationId: string) => void
  onScreen: (card: PipelineCard) => void
}) {
  const allowed = dragging ? allowedStagesFrom(dragging.fromKey) : []
  const canDrop = dragging !== null && allowed.includes(column.key) && dragging.fromKey !== column.key
  const destinations = columns.filter((candidate) => allowedStagesFrom(column.key).includes(candidate.key))

  return (
    <section
      className={canDrop ? 'board__column board__column--target' : 'board__column'}
      aria-label={stageLabel(column.key, column.name)}
      onDragOver={(event) => {
        if (canDrop) {
          event.preventDefault()
        }
      }}
      onDrop={(event) => {
        event.preventDefault()
        if (canDrop && dragging) {
          onDrop(dragging.id)
        }
      }}
    >
      <header className="board__head">
        <h2>{stageLabel(column.key, column.name)}</h2>
        <span className="mono">{column.cards.length}</span>
      </header>

      <div className="board__cards">
        {column.cards.map((card) => (
          <article
            key={card.applicationId}
            className={selected.has(card.applicationId) ? 'board__card board__card--selected' : 'board__card'}
            draggable
            onDragStart={() => onDragStart(card)}
            onDragEnd={onDragEnd}
          >
            <div className="board__card-head">
              <label className="choice__option">
                <input
                  type="checkbox"
                  checked={selected.has(card.applicationId)}
                  onChange={() => onToggle(card.applicationId)}
                  aria-label={t(`Seleccionar a ${card.candidateName}`, `Select ${card.candidateName}`)}
                />
                <span className="board__name">
                  <Link className="link" to={`/candidatos/${card.candidateId}`}>
                    {card.candidateName}
                  </Link>
                </span>
              </label>
            </div>

            <p className="meta">{card.candidateEmail}</p>
            <p className="meta">
              {card.sourceChannelName} · {t(`${card.daysInStage} día${card.daysInStage === 1 ? '' : 's'} en etapa`, `${card.daysInStage} day${card.daysInStage === 1 ? '' : 's'} in stage`)}
            </p>

            <div className="row-actions">
              {card.screeningResult ? (
                <span className={`chip chip--${card.screeningResult === 'failed' ? 'paused' : 'open'}`}>
                  {screeningLabel(card.screeningResult)}
                </span>
              ) : null}
              {card.needsReview ? <span className="chip chip--paused">{t('Revisión', 'Review')}</span> : null}
              {card.overdue ? <span className="chip chip--paused">{t(`Vencida +${card.overdueDays} d`, `Overdue +${card.overdueDays} d`)}</span> : null}
            </div>

            {destinations.length > 0 ? (
              <div className="board__move">
                <select
                  className="field__input"
                  value={targets[card.applicationId] ?? ''}
                  onChange={(event) => onTarget(card.applicationId, event.target.value)}
                  aria-label={t(`Mover a ${card.candidateName} a otra etapa`, `Move ${card.candidateName} to another stage`)}
                >
                  <option value="">{t('Mover a…', 'Move to…')}</option>
                  {destinations.map((destination) => (
                    <option key={destination.stageId} value={destination.stageId}>
                      {destination.name}
                    </option>
                  ))}
                </select>
                <Button
                  variant="quiet"
                  loading={busy}
                  disabled={!targets[card.applicationId]}
                  onClick={() => onMove(card.applicationId)}
                >
                  {t('Mover', 'Move')}
                </Button>
              </div>
            ) : null}

            <button type="button" className="link" onClick={() => onScreen(card)}>
              {t('Filtrar', 'Screen')}
            </button>
          </article>
        ))}
      </div>
    </section>
  )
}
