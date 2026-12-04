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
  { value: 'yes_no', label: 'Sí / No' },
  { value: 'single_choice', label: 'Opción única' },
  { value: 'multi_choice', label: 'Opción múltiple' },
  { value: 'number', label: 'Número' },
  { value: 'date', label: 'Fecha' },
  { value: 'text', label: 'Texto' },
]

const operators: { value: ConditionOperator; label: string }[] = [
  { value: 'equals', label: 'es igual a' },
  { value: 'not_equals', label: 'es distinto de' },
  { value: 'in', label: 'está en' },
  { value: 'is_true', label: 'es verdadero' },
  { value: 'is_false', label: 'es falso' },
  { value: 'greater_than', label: 'es mayor que' },
  { value: 'less_than', label: 'es menor que' },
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
          message: 'El cuestionario necesita un nombre.',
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
          message: 'Un cuestionario del puesto necesita su plantilla.',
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
          <h1>{creating ? 'Nuevo cuestionario' : 'Editar cuestionario'}</h1>
          <p className="meta">
            Las preguntas se guardan completas. Una que depende de otra se muestra sólo cuando la
            condición se cumple.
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
                : 'No se pudo guardar el cuestionario.'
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
                Nombre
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
                Alcance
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
                <option value="general">General</option>
                <option value="job">Del puesto</option>
              </select>
            </div>

            {scope === 'job' ? (
              <div className="field">
                <label className="field__label" htmlFor="questionnaire-template">
                  Plantilla de puesto
                </label>
                <select
                  id="questionnaire-template"
                  className="field__input"
                  value={templateId}
                  onChange={(event) => setTemplateId(event.target.value)}
                >
                  <option value="">Elige una plantilla</option>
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
              <span className="button__label">Agregar pregunta</span>
            </button>
            <Button type="submit" loading={busy}>
              Guardar cuestionario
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
      aria-label={`Pregunta ${index + 1}`}
    >
      <div className="question-editor__head">
        <h2>Pregunta {index + 1}</h2>
        <div className="row-actions">
          <button type="button" className="link" onClick={() => onMove(-1)} disabled={index === 0}>
            Subir
          </button>
          <button type="button" className="link" onClick={() => onMove(1)} disabled={index === all.length - 1}>
            Bajar
          </button>
          <button type="button" className="link" onClick={onRemove}>
            Quitar
          </button>
        </div>
      </div>

      <div className="inline-fields">
        <div className="field">
          <label className="field__label">Código</label>
          <input
            className="field__input"
            type="text"
            value={question.code}
            onChange={(event) => onChange({ code: event.target.value.trim() })}
          />
        </div>

        <div className="field">
          <label className="field__label">Tipo</label>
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
        <label className="field__label">Pregunta</label>
        <textarea
          className="field__input field__textarea"
          rows={2}
          value={question.prompt}
          onChange={(event) => onChange({ prompt: event.target.value })}
        />
      </div>

      <div className="field">
        <label className="field__label">Ayuda (opcional)</label>
        <input
          className="field__input"
          type="text"
          value={question.help}
          onChange={(event) => onChange({ help: event.target.value })}
        />
      </div>

      {choice ? (
        <div className="field">
          <label className="field__label">Opciones, separadas por coma</label>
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
          <span>Obligatoria</span>
        </label>
        <label className="choice__option">
          <input
            type="checkbox"
            checked={question.knockout}
            onChange={(event) => onChange({ knockout: event.target.checked })}
          />
          <span>Knockout</span>
        </label>
        <label className="choice__option">
          <input
            type="checkbox"
            checked={question.redFlag}
            onChange={(event) => onChange({ redFlag: event.target.checked })}
          />
          <span>Bandera roja</span>
        </label>
      </div>

      {question.knockout || question.redFlag ? (
        <div className="field">
          <label className="field__label">Respuesta que dispara la bandera o el knockout</label>
          <input
            className="field__input"
            type="text"
            value={question.expectedText}
            onChange={(event) => onChange({ expectedText: event.target.value })}
            placeholder="false"
          />
          <p className="meta">Escribe el valor tal como llegaría: true, false, un número o un texto.</p>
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
          <span>Depende de otra pregunta</span>
        </label>
        {parents.length === 0 ? (
          <p className="meta">Agrega otra pregunta antes para poder escribir una condición.</p>
        ) : null}
      </div>

      {question.conditionEnabled && parents.length > 0 ? (
        <>
          <div className="inline-fields">
            <div className="field">
              <label className="field__label">Pregunta de la que depende</label>
              <select
                className="field__input"
                value={question.dependsOnCode}
                onChange={(event) => onChange({ dependsOnCode: event.target.value })}
              >
                <option value="">Elige una pregunta</option>
                {parents.map((parent) => (
                  <option key={parent.key} value={parent.code}>
                    {parent.code} · {parent.prompt || 'sin texto'}
                  </option>
                ))}
              </select>
            </div>

            <div className="field">
              <label className="field__label">Condición</label>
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
              <label className="field__label">Valor</label>
              <input
                className="field__input"
                type="text"
                value={question.valueText}
                onChange={(event) => onChange({ valueText: event.target.value })}
              />
            </div>
          ) : null}

          <p className="meta">
            Se muestra si «{question.dependsOnCode || 'la pregunta'}»{' '}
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
