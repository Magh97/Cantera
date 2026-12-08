import { useId, useMemo, useState } from 'react'
import type { PortalHealth, PortalHealthQuestion } from '../../api/portal'
import { Button } from '../../components/Button'
import { t } from '../../i18n/language'

/** V2-038. What the form keeps per question while the candidate edits it. */
export interface HealthAnswerDraft {
  optionId: string | null
  textValue: string
  numberValue: string
  booleanValue: boolean | null
}

interface HealthQuestionState {
  visible: boolean
  required: boolean
}

interface PortalHealthSectionProps {
  health: PortalHealth
  answers: Record<string, HealthAnswerDraft>
  busy: boolean
  onChange: (questionId: string, patch: Partial<HealthAnswerDraft>) => void
  onSave: (submit: boolean) => void
}

/**
 * V2-038. The health section of the portal. The server owns the published version, the visibility
 * and the requirement; the screen only previews them with the conditions the server returned, so a
 * question can appear as soon as its parent is answered. A submitted record is read-only.
 */
export function PortalHealthSection({ health, answers, busy, onChange, onSave }: PortalHealthSectionProps) {
  const [localError, setLocalError] = useState<string | null>(null)

  const states = useMemo(() => Resolve(health, answers), [health, answers])
  const visible = health.questions.filter(
    (row) => row.question.active && (states[row.question.id]?.visible ?? true),
  )
  const required = visible.filter((row) => states[row.question.id]?.required)
  const missing = required.filter((row) => !Answered(row.question.id, answers))
  const answered = visible.filter((row) => Answered(row.question.id, answers)).length

  if (!health.questionnaireId) {
    return <p className="empty">{t('Recursos Humanos todavía no publica el cuestionario de salud.', 'Human Resources has not published the health questionnaire yet.')}</p>
  }

  if (health.submitted) {
    return (
      <div className="portal__health">
        <p className="meta" role="status">
          {health.complete
            ? t('Tu cuestionario está enviado y completo. Ya no se edita.', 'Your questionnaire is submitted and complete. It can no longer be edited.')
            : t('Tu cuestionario está enviado. Si necesitas corregirlo, pide a Recursos Humanos que lo reabra.', 'Your questionnaire is submitted. If you need to correct it, ask Human Resources to reopen it.')}
        </p>
        <ul className="portal__sections">
          {visible.map((row) => (
            <li className="portal__section" key={row.question.id}>
              <div>
                <p>{row.question.text}</p>
                <p className="meta">{AnswerText(row, answers)}</p>
              </div>
            </li>
          ))}
        </ul>
      </div>
    )
  }

  function send(submit: boolean) {
    if (submit && missing.length > 0) {
      setLocalError(
        t(
          `Faltan respuestas obligatorias: ${missing.map((row) => row.question.text).join('; ')}.`,
          `Required answers are missing: ${missing.map((row) => row.question.text).join('; ')}.`,
        ),
      )
      return
    }

    setLocalError(null)
    onSave(submit)
  }

  return (
    <div className="portal__health">
      <p className="meta">
        {t(
          `Versión ${health.version}. Llevas ${answered} de ${required.length} respuestas obligatorias.`,
          `Version ${health.version}. You have ${answered} of ${required.length} required answers.`,
        )}
      </p>

      {localError ? (
        <p className="field__error" role="alert">
          {localError}
        </p>
      ) : null}

      {visible.map((row) => (
        <QuestionField
          key={row.question.id}
          row={row}
          required={states[row.question.id]?.required ?? row.required}
          draft={answers[row.question.id]}
          disabled={busy}
          onChange={(patch) => onChange(row.question.id, patch)}
        />
      ))}

      <div className="portal__actions">
        <Button variant="quiet" loading={busy} onClick={() => send(false)}>
          {t('Guardar borrador', 'Save draft')}
        </Button>
        <Button loading={busy} onClick={() => send(true)}>
          {t('Enviar cuestionario', 'Submit questionnaire')}
        </Button>
      </div>
    </div>
  )
}

interface QuestionFieldProps {
  row: PortalHealthQuestion
  required: boolean
  draft: HealthAnswerDraft | undefined
  disabled: boolean
  onChange: (patch: Partial<HealthAnswerDraft>) => void
}

function QuestionField({ row, required, draft, disabled, onChange }: QuestionFieldProps) {
  const id = useId()
  const { question } = row

  if (question.kind === 'single_choice') {
    return (
      <fieldset className="portal__question">
        <legend>
          {question.text} {required ? <span className="tag">{t('Obligatoria', 'Required')}</span> : null}
        </legend>
        {question.helpText ? <p className="meta">{question.helpText}</p> : null}
        <div className="portal__choices">
          {question.options
            .filter((option) => option.active)
            .map((option) => (
              <label className="portal__choice" key={option.id} htmlFor={`${id}-${option.id}`}>
                <input
                  id={`${id}-${option.id}`}
                  type="radio"
                  name={id}
                  checked={draft?.optionId === option.id}
                  disabled={disabled}
                  onChange={() => onChange({ optionId: option.id })}
                />
                <span>{option.label}</span>
              </label>
            ))}
        </div>
      </fieldset>
    )
  }

  if (question.kind === 'boolean') {
    return (
      <fieldset className="portal__question">
        <legend>
          {question.text} {required ? <span className="tag">{t('Obligatoria', 'Required')}</span> : null}
        </legend>
        {question.helpText ? <p className="meta">{question.helpText}</p> : null}
        <div className="portal__choices">
          {[
            { value: true, label: t('Sí', 'Yes') },
            { value: false, label: t('No', 'No') },
          ].map((choice) => (
            <label className="portal__choice" key={choice.label} htmlFor={`${id}-${choice.label}`}>
              <input
                id={`${id}-${choice.label}`}
                type="radio"
                name={id}
                checked={draft?.booleanValue === choice.value}
                disabled={disabled}
                onChange={() => onChange({ booleanValue: choice.value })}
              />
              <span>{choice.label}</span>
            </label>
          ))}
        </div>
      </fieldset>
    )
  }

  return (
    <div className="field portal__question">
      <label className="field__label" htmlFor={id}>
        {question.text} {required ? <span className="tag">{t('Obligatoria', 'Required')}</span> : null}
      </label>
      {question.helpText ? <p className="meta">{question.helpText}</p> : null}
      <input
        id={id}
        className="field__input"
        type={question.kind === 'number' ? 'number' : 'text'}
        inputMode={question.kind === 'number' ? 'decimal' : undefined}
        step={question.kind === 'number' ? 'any' : undefined}
        value={question.kind === 'number' ? draft?.numberValue ?? '' : draft?.textValue ?? ''}
        disabled={disabled}
        aria-required={required || undefined}
        onChange={(event) =>
          question.kind === 'number'
            ? onChange({ numberValue: event.target.value })
            : onChange({ textValue: event.target.value })
        }
      />
    </div>
  )
}

/** The same rule the server runs: a conditioned question shows only with its parent option. */
function Resolve(
  health: PortalHealth,
  answers: Record<string, HealthAnswerDraft>,
): Record<string, HealthQuestionState> {
  const byQuestion = new Map<string, PortalHealth['conditions']>()

  for (const condition of health.conditions ?? []) {
    byQuestion.set(condition.questionId, [...(byQuestion.get(condition.questionId) ?? []), condition])
  }

  const states: Record<string, HealthQuestionState> = {}

  for (const row of health.questions) {
    const conditions = byQuestion.get(row.question.id)

    if (!conditions || conditions.length === 0) {
      states[row.question.id] = { visible: true, required: row.question.required }
      continue
    }

    let visible = false
    let required = row.question.required

    for (const condition of conditions) {
      if (answers[condition.parentQuestionId]?.optionId === condition.parentOptionId) {
        visible = true
        required = required || condition.effect === 'required'
      }
    }

    states[row.question.id] = { visible, required: visible && required }
  }

  return states
}

function Answered(questionId: string, answers: Record<string, HealthAnswerDraft>): boolean {
  const draft = answers[questionId]

  return Boolean(
    draft &&
      (draft.optionId ||
        draft.textValue.trim().length > 0 ||
        draft.numberValue.trim().length > 0 ||
        draft.booleanValue !== null),
  )
}

function AnswerText(row: PortalHealthQuestion, answers: Record<string, HealthAnswerDraft>): string {
  const draft = answers[row.question.id]

  if (!draft) {
    return t('Sin respuesta', 'No answer')
  }

  if (row.question.kind === 'single_choice') {
    return row.question.options.find((option) => option.id === draft.optionId)?.label ?? t('Sin respuesta', 'No answer')
  }

  if (row.question.kind === 'boolean') {
    return draft.booleanValue === true ? t('Sí', 'Yes') : draft.booleanValue === false ? t('No', 'No') : t('Sin respuesta', 'No answer')
  }

  if (row.question.kind === 'number') {
    return draft.numberValue.trim() || t('Sin respuesta', 'No answer')
  }

  return draft.textValue.trim() || t('Sin respuesta', 'No answer')
}
