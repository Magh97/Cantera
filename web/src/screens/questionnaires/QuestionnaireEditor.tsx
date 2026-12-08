import { useEffect, useState, type FormEvent } from 'react'
import { useNavigate, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import { listTemplates, type JobTemplate } from '../../api/catalogs'
import {
  createQuestionnaire,
  getQuestionnaire,
  updateQuestionnaire,
  type ConditionOperator,
  type QuestionKind,
  type QuestionnaireDraft,
  type QuestionnaireView,
} from '../../api/questionnaires'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { t } from '../../i18n/language'
import { CatalogsNav } from '../catalogs/CatalogsNav'

interface EditorQuestion {
  key: string
  code: string
  kind: QuestionKind
  prompt: string
  help: string
  required: boolean
  knockout: boolean
  redFlag: boolean
  optionsText: string
  expectedText: string
  conditionEnabled: boolean
  dependsOnCode: string
  operator: ConditionOperator
  valueText: string
}

const kinds: { value: QuestionKind; label: string }[] = [
  { value: 'yes_no', label: t('Sí / No', 'Yes / No') },
  { value: 'single_choice', label: t('Opción única', 'Single choice') },
  { value: 'multi_choice', label: t('Opción múltiple', 'Multiple choice') },
  { value: 'number', label: t('Número', 'Number') },
  { value: 'date', label: t('Fecha', 'Date') },
  { value: 'text', label: t('Texto', 'Text') },
]

const operators: { value: ConditionOperator; label: string }[] = [
  { value: 'equals', label: t('es igual a', 'equals') },
  { value: 'not_equals', label: t('es distinto de', 'does not equal') },
  { value: 'in', label: t('está en', 'is one of') },
  { value: 'is_true', label: t('es verdadero', 'is true') },
  { value: 'is_false', label: t('es falso', 'is false') },
  { value: 'greater_than', label: t('es mayor que', 'is greater than') },
  { value: 'less_than', label: t('es menor que', 'is less than') },
]

/**
 * UI.md section 8, `Questionnaire editor`. The definition is saved whole, and a dependent question
 * is indented under the parent it waits for, with the condition written in words. The parent list
 * never offers the question itself: a question waiting for its own answer is never shown.
 */
export function QuestionnaireEditor() {
  const { id } = useParams()
  const navigate = useNavigate()
  const creating = !id || id === 'nuevo'

  const [name, setName] = useState('')
  const [scope, setScope] = useState<'general' | 'job'>('general')
  const [templateId, setTemplateId] = useState('')
  const [questions, setQuestions] = useState<EditorQuestion[]>([])
  const [templates, setTemplates] = useState<JobTemplate[]>([])
  const [loading, setLoading] = useState(!creating)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    let alive = true

    listTemplates(currentToken())
      .then((rows) => alive && setTemplates(rows))
      .catch(() => undefined)

    if (!creating && id) {
      getQuestionnaire(currentToken(), id)
        .then((loaded) => {
          if (alive) {
            hydrate(loaded)
            setLoading(false)
          }
        })
        .catch((error) => {
          if (alive) {
            setFailure(error instanceof ApiFailure ? error : null)
            setLoading(false)
          }
        })
    }

    return () => {
      alive = false
    }
  }, [creating, id])

  function hydrate(questionnaire: QuestionnaireView) {
    setName(questionnaire.name)
    setScope(questionnaire.scope)
    setTemplateId(questionnaire.jobTemplateId ?? '')
    setQuestions(questionnaire.questions.map(fromView))
  }

  function update(index: number, patch: Partial<EditorQuestion>) {
    setQuestions((current) => current.map((question, at) => (at === index ? { ...question, ...patch } : question)))
  }

  function addQuestion() {
    setQuestions((current) => [...current, blankQuestion(current.length + 1)])
  }

  function removeQuestion(index: number) {
    setQuestions((current) => current.filter((_, at) => at !== index))
  }

  function move(index: number, delta: number) {
    setQuestions((current) => {
      const target = index + delta
      if (target < 0 || target >= current.length) {
        return current
      }

      const copy = [...current]
      const [item] = copy.splice(index, 1)
      copy.splice(target, 0, item)
      return copy
    })
  }

  async function submit(event: FormEvent) {
    event.preventDefault()

    if (name.trim().length === 0) {
      setFailure(
        new ApiFailure({
          code: 'VALIDATION_FAILED',
          message: t('El cuestionario necesita un nombre.', 'The questionnaire needs a name.'),
          field: 'name',
          correlationId: '',
        }),
      )
      return
    }

    if (scope === 'job' && templateId.length === 0) {
      setFailure(
        new ApiFailure({
          code: 'VALIDATION_FAILED',
          message: t('Un cuestionario del puesto necesita su plantilla.', 'A job questionnaire needs its template.'),
          field: 'jobTemplateId',
          correlationId: '',
        }),
      )
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      const draft = toDraft(name.trim(), scope, scope === 'job' ? templateId : null, questions)
      const saved = creating
        ? await createQuestionnaire(currentToken(), draft)
        : await updateQuestionnaire(currentToken(), id!, draft)

      if (saved.id !== id) {
        navigate(`/catalogos/cuestionarios/${saved.id}`, { replace: true })
      } else {
        hydrate(saved)
      }
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{creating ? t('Nuevo cuestionario', 'New questionnaire') : t('Editar cuestionario', 'Edit questionnaire')}</h1>
          <p className="meta">
            {t(
              'Las preguntas se guardan completas. Una que depende de otra se muestra sólo cuando la condición se cumple.',
              'Questions are saved whole. One that depends on another is shown only when the condition is met.',
            )}
          </p>
        </div>
      </header>

      <CatalogsNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'QUESTION_CONDITION_INVALID'
              ? failure.message
              : failure.code === 'VALIDATION_FAILED'
                ? failure.message
                : t('No se pudo guardar el cuestionario.', 'The questionnaire could not be saved.')
          }
        />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading ? (
        <form className="form" onSubmit={(event) => void submit(event)}>
          <div className="inline-fields">
            <div className="field">
              <label className="field__label" htmlFor="questionnaire-name">
                {t('Nombre', 'Name')}
              </label>
              <input
                id="questionnaire-name"
                className="field__input"
                type="text"
                value={name}
                onChange={(event) => setName(event.target.value)}
              />
            </div>

            <div className="field">
              <label className="field__label" htmlFor="questionnaire-scope">
                {t('Alcance', 'Scope')}
              </label>
              <select
                id="questionnaire-scope"
                className="field__input"
                value={scope}
                onChange={(event) => {
                  const next = event.target.value as 'general' | 'job'
                  setScope(next)
                  if (next === 'general') {
                    setTemplateId('')
                  }
                }}
              >
                <option value="general">{t('General', 'General')}</option>
                <option value="job">{t('Del puesto', 'For the job')}</option>
              </select>
            </div>

            {scope === 'job' ? (
              <div className="field">
                <label className="field__label" htmlFor="questionnaire-template">
                  {t('Plantilla de puesto', 'Job template')}
                </label>
                <select
                  id="questionnaire-template"
                  className="field__input"
                  value={templateId}
                  onChange={(event) => setTemplateId(event.target.value)}
                >
                  <option value="">{t('Elige una plantilla', 'Choose a template')}</option>
                  {templates.map((template) => (
                    <option key={template.id} value={template.id}>
                      {template.name} · v{template.version}
                    </option>
                  ))}
                </select>
              </div>
            ) : null}
          </div>

          <div className="question-list">
            {questions.map((question, index) => (
              <QuestionEditor
                key={question.key}
                question={question}
                index={index}
                all={questions}
                onChange={(patch) => update(index, patch)}
                onRemove={() => removeQuestion(index)}
                onMove={(delta) => move(index, delta)}
              />
            ))}
          </div>

          <div className="form__actions">
            <button className="button button--quiet" type="button" onClick={addQuestion}>
              <span className="button__label">{t('Agregar pregunta', 'Add question')}</span>
            </button>
            <Button type="submit" loading={busy}>
              {t('Guardar cuestionario', 'Save questionnaire')}
            </Button>
          </div>
        </form>
      ) : null}
    </article>
  )
}

function QuestionEditor({
  question,
  index,
  all,
  onChange,
  onRemove,
  onMove,
}: {
  question: EditorQuestion
  index: number
  all: EditorQuestion[]
  onChange: (patch: Partial<EditorQuestion>) => void
  onRemove: () => void
  onMove: (delta: number) => void
}) {
  const parents = all.filter((candidate) => candidate.code !== question.code && candidate.code.length > 0)
  const choice = question.kind === 'single_choice' || question.kind === 'multi_choice'
  const needsValue = question.operator !== 'is_true' && question.operator !== 'is_false'

  return (
    <section
      className={question.conditionEnabled ? 'panel question-editor question-editor--dependent' : 'panel question-editor'}
      aria-label={t(`Pregunta ${index + 1}`, `Question ${index + 1}`)}
    >
      <div className="question-editor__head">
        <h2>{t('Pregunta', 'Question')} {index + 1}</h2>
        <div className="row-actions">
          <button type="button" className="link" onClick={() => onMove(-1)} disabled={index === 0}>
            {t('Subir', 'Move up')}
          </button>
          <button type="button" className="link" onClick={() => onMove(1)} disabled={index === all.length - 1}>
            {t('Bajar', 'Move down')}
          </button>
          <button type="button" className="link" onClick={onRemove}>
            {t('Quitar', 'Remove')}
          </button>
        </div>
      </div>

      <div className="inline-fields">
        <div className="field">
          <label className="field__label">{t('Código', 'Code')}</label>
          <input
            className="field__input"
            type="text"
            value={question.code}
            onChange={(event) => onChange({ code: event.target.value.trim() })}
          />
        </div>

        <div className="field">
          <label className="field__label">{t('Tipo', 'Type')}</label>
          <select
            className="field__input"
            value={question.kind}
            onChange={(event) => onChange({ kind: event.target.value as QuestionKind })}
          >
            {kinds.map((kind) => (
              <option key={kind.value} value={kind.value}>
                {kind.label}
              </option>
            ))}
          </select>
        </div>
      </div>

      <div className="field">
        <label className="field__label">{t('Pregunta', 'Question')}</label>
        <textarea
          className="field__input field__textarea"
          rows={2}
          value={question.prompt}
          onChange={(event) => onChange({ prompt: event.target.value })}
        />
      </div>

      <div className="field">
        <label className="field__label">{t('Ayuda (opcional)', 'Help (optional)')}</label>
        <input
          className="field__input"
          type="text"
          value={question.help}
          onChange={(event) => onChange({ help: event.target.value })}
        />
      </div>

      {choice ? (
        <div className="field">
          <label className="field__label">{t('Opciones, separadas por coma', 'Options, separated by commas')}</label>
          <input
            className="field__input"
            type="text"
            value={question.optionsText}
            onChange={(event) => onChange({ optionsText: event.target.value })}
          />
        </div>
      ) : null}

      <div className="flags">
        <label className="choice__option">
          <input
            type="checkbox"
            checked={question.required}
            onChange={(event) => onChange({ required: event.target.checked })}
          />
          <span>{t('Obligatoria', 'Mandatory')}</span>
        </label>
        <label className="choice__option">
          <input
            type="checkbox"
            checked={question.knockout}
            onChange={(event) => onChange({ knockout: event.target.checked })}
          />
          <span>{t('Knockout', 'Knockout')}</span>
        </label>
        <label className="choice__option">
          <input
            type="checkbox"
            checked={question.redFlag}
            onChange={(event) => onChange({ redFlag: event.target.checked })}
          />
          <span>{t('Bandera roja', 'Red flag')}</span>
        </label>
      </div>

      {question.knockout || question.redFlag ? (
        <div className="field">
          <label className="field__label">{t('Respuesta que dispara la bandera o el knockout', 'Answer that triggers the flag or knockout')}</label>
          <input
            className="field__input"
            type="text"
            value={question.expectedText}
            onChange={(event) => onChange({ expectedText: event.target.value })}
            placeholder="false"
          />
          <p className="meta">
            {t('Escribe el valor tal como llegaría: true, false, un número o un texto.', 'Enter the value as it would arrive: true, false, a number or a text.')}
          </p>
        </div>
      ) : null}

      <div className="field">
        <label className="choice__option">
          <input
            type="checkbox"
            checked={question.conditionEnabled}
            disabled={parents.length === 0}
            onChange={(event) => onChange({ conditionEnabled: event.target.checked })}
          />
          <span>{t('Depende de otra pregunta', 'Depends on another question')}</span>
        </label>
        {parents.length === 0 ? (
          <p className="meta">
            {t('Agrega otra pregunta antes para poder escribir una condición.', 'Add another question first to be able to write a condition.')}
          </p>
        ) : null}
      </div>

      {question.conditionEnabled && parents.length > 0 ? (
        <>
          <div className="inline-fields">
            <div className="field">
              <label className="field__label">{t('Pregunta de la que depende', 'Question it depends on')}</label>
              <select
                className="field__input"
                value={question.dependsOnCode}
                onChange={(event) => onChange({ dependsOnCode: event.target.value })}
              >
                <option value="">{t('Elige una pregunta', 'Choose a question')}</option>
                {parents.map((parent) => (
                  <option key={parent.key} value={parent.code}>
                    {parent.code} · {parent.prompt || t('sin texto', 'no text')}
                  </option>
                ))}
              </select>
            </div>

            <div className="field">
              <label className="field__label">{t('Condición', 'Condition')}</label>
              <select
                className="field__input"
                value={question.operator}
                onChange={(event) => onChange({ operator: event.target.value as ConditionOperator })}
              >
                {operators.map((operator) => (
                  <option key={operator.value} value={operator.value}>
                    {operator.label}
                  </option>
                ))}
              </select>
            </div>
          </div>

          {needsValue ? (
            <div className="field">
              <label className="field__label">{t('Valor', 'Value')}</label>
              <input
                className="field__input"
                type="text"
                value={question.valueText}
                onChange={(event) => onChange({ valueText: event.target.value })}
              />
            </div>
          ) : null}

          <p className="meta">
            {t('Se muestra si', 'Shown if')} «{question.dependsOnCode || t('la pregunta', 'the question')}»{' '}
            {operators.find((operator) => operator.value === question.operator)?.label}
            {needsValue ? ` ${question.valueText}` : ''}.
          </p>
        </>
      ) : null}
    </section>
  )
}

function blankQuestion(order: number): EditorQuestion {
  return {
    key: `${Date.now()}-${order}-${Math.random().toString(16).slice(2)}`,
    code: '',
    kind: 'yes_no',
    prompt: '',
    help: '',
    required: true,
    knockout: false,
    redFlag: false,
    optionsText: '',
    expectedText: '',
    conditionEnabled: false,
    dependsOnCode: '',
    operator: 'equals',
    valueText: '',
  }
}

function fromView(question: QuestionnaireView['questions'][number]): EditorQuestion {
  return {
    key: question.id,
    code: question.code,
    kind: question.kind,
    prompt: question.prompt,
    help: question.help ?? '',
    required: question.required,
    knockout: question.knockout,
    redFlag: question.redFlag,
    optionsText: parseOptions(question.options),
    expectedText: valueText(question.expectedValue),
    conditionEnabled: question.condition !== null,
    dependsOnCode: question.condition?.dependsOnCode ?? '',
    operator: question.condition?.operator ?? 'equals',
    valueText: valueText(question.condition?.value ?? null),
  }
}

function toDraft(
  name: string,
  scope: 'general' | 'job',
  templateId: string | null,
  questions: EditorQuestion[],
): QuestionnaireDraft {
  return {
    name,
    scope,
    jobTemplateId: templateId,
    questions: questions.map((question, index) => ({
      code: question.code,
      orderNo: index + 1,
      kind: question.kind,
      prompt: question.prompt,
      help: question.help || null,
      required: question.required,
      knockout: question.knockout,
      redFlag: question.redFlag,
      options: question.optionsText
        .split(',')
        .map((option) => option.trim())
        .filter((option) => option.length > 0),
      expectedValue: parseValue(question.expectedText),
      condition:
        question.conditionEnabled && question.dependsOnCode
          ? {
              dependsOnCode: question.dependsOnCode,
              operator: question.operator,
              value: parseValue(question.valueText),
            }
          : null,
    })),
  }
}

function parseValue(text: string): unknown {
  const trimmed = text.trim()

  if (trimmed.length === 0) {
    return undefined
  }

  try {
    return JSON.parse(trimmed)
  } catch {
    return trimmed
  }
}

function valueText(value: string | null): string {
  if (!value) {
    return ''
  }

  try {
    const parsed = JSON.parse(value) as unknown
    return typeof parsed === 'string' ? parsed : JSON.stringify(parsed)
  } catch {
    return value
  }
}

function parseOptions(value: string): string {
  try {
    const parsed = JSON.parse(value) as unknown
    return Array.isArray(parsed) ? parsed.join(', ') : ''
  } catch {
    return ''
  }
}
