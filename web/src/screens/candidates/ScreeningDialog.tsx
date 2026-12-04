import { useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import { screenApplication, type ScreeningResult } from '../../api/pipeline'
import {
  getVacancyQuestionnaires,
  type ResolvedQuestion,
  type VacancyQuestionnaires,
} from '../../api/questionnaires'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { screeningResult as resultLabel } from '../../i18n/labels'

type Answers = Record<string, unknown>

/**
 * T-073 and SCR-03. The capture renders only the questions whose condition holds against the answers
 * so far, so a dependent question appears and disappears while the recruiter writes. The knockout is
 * announced before submit; the server still decides the stored result.
 */
export function ScreeningDialog({
  applicationId,
  vacancyId,
  candidateName,
  onClose,
  onScreened,
}: {
  applicationId: string
  vacancyId: string
  candidateName: string
  onClose: () => void
  onScreened: () => void
}) {
  const [questionnaire, setQuestionnaire] = useState<VacancyQuestionnaires | null>(null)
  const [answers, setAnswers] = useState<Answers>({})
  const [summary, setSummary] = useState('')
  const [note, setNote] = useState('')
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [result, setResult] = useState<ScreeningResult | null>(null)

  useEffect(() => {
    let alive = true

    getVacancyQuestionnaires(currentToken(), vacancyId)
      .then((loaded) => {
        if (alive) {
          setQuestionnaire(loaded)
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
  }, [vacancyId])

  const byCode = new Map((questionnaire?.questions ?? []).map((question) => [question.code, question]))
  const visible = (questionnaire?.questions ?? []).filter((question) => visibleOf(question, answers, byCode))
  const knockouts = visible.filter(
    (question) =>
      question.knockout &&
      answers[question.code] !== undefined &&
      matches(question.expectedValue, answers[question.code]),
  )

  function answer(code: string, value: unknown) {
    setAnswers((current) => ({ ...current, [code]: value }))
  }

  async function submit() {
    const missing = visible.find(
      (question) => question.required && (answers[question.code] === undefined || answers[question.code] === ''),
    )

    if (missing) {
      setFailure(
        new ApiFailure({
          code: 'QUESTION_ANSWER_REQUIRED',
          message: `Falta responder «${missing.prompt}».`,
          field: 'answers',
          correlationId: '',
        }),
      )
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      const payload = visible
        .filter((question) => answers[question.code] !== undefined)
        .map((question) => ({ code: question.code, value: answers[question.code] }))

      const decided = await screenApplication(
        currentToken(),
        applicationId,
        payload,
        summary.trim() || undefined,
        note.trim() ? [note.trim()] : undefined,
      )

      setResult(decided)
      onScreened()
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="panel" role="dialog" aria-labelledby="screening-titulo">
      <h2 id="screening-titulo">Filtro de {candidateName}</h2>
      <p className="meta">
        {questionnaire?.general?.name ?? 'Cuestionario general'}
        {questionnaire?.job ? ` · ${questionnaire.job.name}` : ''}
      </p>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'QUESTION_ANSWER_REQUIRED'
              ? failure.message
              : failure.code === 'CONSENT_REQUIRED'
                ? 'Registra el aviso de privacidad antes de filtrar.'
                : 'No se pudo guardar el filtro.'
          }
        />
      ) : null}

      {loading ? (
        <p className="meta" aria-busy="true">
          Leyendo el cuestionario…
        </p>
      ) : null}

      {!loading && visible.length === 0 ? (
        <p className="meta">La vacante no tiene preguntas para responder.</p>
      ) : null}

      {!loading && result === null
        ? visible.map((question) => (
            <QuestionField
              key={question.id}
              question={question}
              value={answers[question.code]}
              onChange={(value) => answer(question.code, value)}
            />
          ))
        : null}

      {knockouts.length > 0 && result === null ? (
        <p className="field__error" role="status">
          Una respuesta deja la postulación como rechazada: {knockouts.map((question) => question.prompt).join(' · ')}
        </p>
      ) : null}

      {result === null ? (
        <>
          <div className="field">
            <label className="field__label" htmlFor="screening-summary">
              Resumen del filtro (opcional)
            </label>
            <textarea
              id="screening-summary"
              className="field__input field__textarea"
              rows={2}
              value={summary}
              onChange={(event) => setSummary(event.target.value)}
            />
          </div>

          <div className="field">
            <label className="field__label" htmlFor="screening-note">
              Nota para el panel (opcional)
            </label>
            <input
              id="screening-note"
              className="field__input"
              type="text"
              value={note}
              onChange={(event) => setNote(event.target.value)}
            />
          </div>
        </>
      ) : null}

      {result ? (
        <div className="panel" role="status">
          <p>
            Resultado: <strong>{resultLabel(result.result)}</strong>
            {result.needsReview ? ' · marcada para revisión' : ''}
          </p>
          <p className="meta">
            {result.questions.filter((question) => question.visible && question.knockoutTriggered).length} knockout(s) ·
            guardado con el actor y la hora.
          </p>
        </div>
      ) : null}

      <div className="form__actions">
        {result === null ? (
          <Button loading={busy} onClick={() => void submit()} disabled={loading || !questionnaire}>
            Guardar filtro
          </Button>
        ) : null}
        <Button variant="quiet" onClick={onClose}>
          {result ? 'Cerrar' : 'Cancelar'}
        </Button>
      </div>
    </section>
  )
}

function QuestionField({
  question,
  value,
  onChange,
}: {
  question: ResolvedQuestion
  value: unknown
  onChange: (value: unknown) => void
}) {
  const options = parseOptions(question.options)

  if (question.kind === 'yes_no') {
    return (
      <div className="field">
        <label className="field__label">{question.prompt}</label>
        <select
          className="field__input"
          value={value === true ? 'true' : value === false ? 'false' : ''}
          onChange={(event) => onChange(event.target.value === '' ? undefined : event.target.value === 'true')}
        >
          <option value="">Sin responder</option>
          <option value="true">Sí</option>
          <option value="false">No</option>
        </select>
      </div>
    )
  }

  if (question.kind === 'single_choice') {
    return (
      <div className="field">
        <label className="field__label">{question.prompt}</label>
        <select
          className="field__input"
          value={typeof value === 'string' ? value : ''}
          onChange={(event) => onChange(event.target.value || undefined)}
        >
          <option value="">Sin responder</option>
          {options.map((option) => (
            <option key={option} value={option}>
              {option}
            </option>
          ))}
        </select>
      </div>
    )
  }

  if (question.kind === 'multi_choice') {
    const chosen = Array.isArray(value) ? (value as string[]) : []

    return (
      <fieldset className="field">
        <legend className="field__label">{question.prompt}</legend>
        {options.map((option) => (
          <label key={option} className="choice__option">
            <input
              type="checkbox"
              checked={chosen.includes(option)}
              onChange={(event) => {
                const next = event.target.checked
                  ? [...chosen, option]
                  : chosen.filter((candidate) => candidate !== option)
                onChange(next.length > 0 ? next : undefined)
              }}
            />
            <span>{option}</span>
          </label>
        ))}
      </fieldset>
    )
  }

  return (
    <div className="field">
      <label className="field__label">{question.prompt}</label>
      <input
        className="field__input"
        type={question.kind === 'number' ? 'number' : question.kind === 'date' ? 'date' : 'text'}
        value={value === undefined || value === null ? '' : String(value)}
        onChange={(event) => {
          const text = event.target.value
          onChange(text === '' ? undefined : question.kind === 'number' ? Number(text) : text)
        }}
      />
    </div>
  )
}

function visibleOf(
  question: ResolvedQuestion,
  answers: Answers,
  byCode: Map<string, ResolvedQuestion>,
): boolean {
  if (!question.condition) {
    return true
  }

  const parent = byCode.get(question.condition.dependsOnCode)

  if (!parent || !visibleOf(parent, answers, byCode)) {
    return false
  }

  const answer = answers[parent.code]

  if (answer === undefined) {
    return false
  }

  return holds(question.condition.operator, question.condition.value, answer)
}

function holds(operator: string, valueText: string | null, answer: unknown): boolean {
  const value = parseValue(valueText)

  switch (operator) {
    case 'equals':
      return same(answer, value)
    case 'not_equals':
      return !same(answer, value)
    case 'in':
      return Array.isArray(value) && value.some((candidate) => same(candidate, answer))
    case 'is_true':
      return answer === true
    case 'is_false':
      return answer === false
    case 'greater_than':
      return Number(answer) > Number(value)
    case 'less_than':
      return Number(answer) < Number(value)
    default:
      return false
  }
}

function matches(expected: string | null, answer: unknown): boolean {
  return same(parseValue(expected), answer)
}

function same(left: unknown, right: unknown): boolean {
  return JSON.stringify(left) === JSON.stringify(right)
}

function parseValue(text: string | null): unknown {
  if (!text) {
    return null
  }

  try {
    return JSON.parse(text)
  } catch {
    return text
  }
}

function parseOptions(text: string): string[] {
  try {
    const parsed = JSON.parse(text) as unknown
    return Array.isArray(parsed) ? parsed.map(String) : []
  } catch {
    return []
  }
}
