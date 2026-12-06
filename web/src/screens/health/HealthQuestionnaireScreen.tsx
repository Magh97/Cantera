import { useEffect, useState, type FormEvent } from 'react'
import {
  addHealthOption,
  addHealthQuestion,
  createHealthDraft,
  getHealthQuestionnaire,
  listHealthQuestionnaires,
  publishHealthQuestionnaire,
  retireHealthQuestionnaire,
  updateHealthOption,
  updateHealthQuestion,
  type HealthQuestion,
  type HealthQuestionnaire,
} from '../../api/health'
import { ApiFailure } from '../../api/client'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'

/**
 * V2-030. The health questionnaire editor. A draft accepts questions and options; publishing it
 * retires the previous version and leaves the new one read-only. Only RH and the administrator reach
 * this screen, and the API refuses everybody else with 403.
 */
export function HealthQuestionnaireScreen() {
  const [versions, setVersions] = useState<HealthQuestionnaire[]>([])
  const [selected, setSelected] = useState<HealthQuestionnaire | null>(null)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [busy, setBusy] = useState(false)
  const [questionText, setQuestionText] = useState('')
  const [questionKind, setQuestionKind] = useState('text')
  const [questionRequired, setQuestionRequired] = useState(false)
  const [editing, setEditing] = useState<{ id: string; text: string; position: number; required: boolean; active: boolean } | null>(null)
  const [optionDrafts, setOptionDrafts] = useState<Record<string, string>>({})
  const [optionLabels, setOptionLabels] = useState<Record<string, string>>({})

  useEffect(() => {
    refreshList().catch(show)
  }, [])

  function show(error: unknown) {
    setFailure(error instanceof ApiFailure ? error : null)
  }

  async function refreshList(selectId?: string) {
    const token = currentToken()
    const rows = await listHealthQuestionnaires(token)
    setVersions(rows)
    const wanted = selectId ?? selected?.id ?? rows.find((row) => row.status === 'published')?.id ?? rows[0]?.id

    if (wanted) {
      setSelected(await getHealthQuestionnaire(token, wanted))
    }
  }

  async function run(action: () => Promise<HealthQuestionnaire>) {
    setBusy(true)
    setFailure(null)

    try {
      const updated = await action()
      setSelected(updated)
      await refreshList(updated.id)
    } catch (error) {
      show(error)
    } finally {
      setBusy(false)
    }
  }

  async function open(id: string) {
    setFailure(null)
    try {
      setSelected(await getHealthQuestionnaire(currentToken(), id))
    } catch (error) {
      show(error)
    }
  }

  async function addQuestion(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    if (!selected) {
      return
    }

    await run(() =>
      addHealthQuestion(currentToken(), selected.id, {
        text: questionText,
        kind: questionKind,
        required: questionRequired,
      }),
    )
    setQuestionText('')
    setQuestionRequired(false)
  }

  async function saveQuestion(question: HealthQuestion) {
    if (!editing) {
      return
    }

    await run(() =>
      updateHealthQuestion(currentToken(), question.id, {
        text: editing.text,
        position: editing.position,
        required: editing.required,
        active: editing.active,
      }),
    )
    setEditing(null)
  }

  async function addOption(question: HealthQuestion) {
    const label = (optionDrafts[question.id] ?? '').trim()

    if (!label) {
      return
    }

    await run(() => addHealthOption(currentToken(), question.id, { label }))
    setOptionDrafts((current) => ({ ...current, [question.id]: '' }))
  }

  async function saveOption(optionId: string, label: string) {
    await run(() => updateHealthOption(currentToken(), optionId, { label }))
    setOptionLabels((current) => ({ ...current, [optionId]: '' }))
  }

  const draft = selected?.status === 'draft'

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Cuestionario de salud</h1>
          <p className="meta">
            Una versión publicada no se edita. Publicar la siguiente retira la anterior y el portal
            empieza a pedirla.
          </p>
        </div>
        <div className="row-actions">
          <Button loading={busy} onClick={() => void run(() => createHealthDraft(currentToken()))}>
            Nueva versión
          </Button>
          {selected?.status === 'draft' ? (
            <Button loading={busy} onClick={() => void run(() => publishHealthQuestionnaire(currentToken(), selected.id))}>
              Publicar
            </Button>
          ) : null}
          {selected?.status === 'published' ? (
            <Button
              variant="quiet"
              loading={busy}
              onClick={() => void run(() => retireHealthQuestionnaire(currentToken(), selected.id))}
            >
              Retirar
            </Button>
          ) : null}
        </div>
      </header>

      {failure ? <ErrorNotice failure={failure} message="No se pudo guardar el cuestionario." /> : null}

      <section className="panel" aria-labelledby="versions-title">
        <h2 id="versions-title">Versiones</h2>
        {versions.length === 0 ? (
          <p className="empty">Todavía no hay una versión. Crea la primera.</p>
        ) : (
          <table className="table">
            <thead>
              <tr>
                <th scope="col">Versión</th>
                <th scope="col">Estado</th>
                <th scope="col">Publicada</th>
                <th scope="col">Acciones</th>
              </tr>
            </thead>
            <tbody>
              {versions.map((version) => (
                <tr key={version.id}>
                  <td className="mono">{version.version}</td>
                  <td>{statusWord(version.status)}</td>
                  <td>{version.publishedAt ? new Date(version.publishedAt).toLocaleDateString('es-MX') : '—'}</td>
                  <td>
                    <button type="button" className="link" onClick={() => void open(version.id)}>
                      Abrir
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>

      {selected ? (
        <>
          <section className="panel" aria-labelledby="questions-title">
            <h2 id="questions-title">Versión {selected.version}</h2>
            <p className="meta">{selected.questions.length} preguntas · {statusWord(selected.status)}</p>

            {draft ? (
              <form className="inline-fields" onSubmit={addQuestion}>
                <Field label="Pregunta nueva" type="text" value={questionText} onChange={setQuestionText} autoComplete="off" disabled={busy} />
                <div className="field">
                  <label className="field__label" htmlFor="health-kind">Tipo</label>
                  <select
                    id="health-kind"
                    className="field__input"
                    value={questionKind}
                    onChange={(event) => setQuestionKind(event.target.value)}
                    disabled={busy}
                  >
                    <option value="text">Texto</option>
                    <option value="single_choice">Una opción</option>
                    <option value="boolean">Sí o no</option>
                    <option value="number">Número</option>
                  </select>
                </div>
                <label className="field__label">
                  <input
                    type="checkbox"
                    checked={questionRequired}
                    onChange={(event) => setQuestionRequired(event.target.checked)}
                    disabled={busy}
                  />{' '}
                  Obligatoria
                </label>
                <Button type="submit" loading={busy}>
                  Agregar pregunta
                </Button>
              </form>
            ) : null}

            {selected.questions.length === 0 ? (
              <p className="empty">La versión no tiene preguntas.</p>
            ) : (
              <ol className="health-questions">
                {selected.questions.map((question) => (
                  <li className="panel health-question" key={question.id}>
                    <div className="health-question__head">
                      <div>
                        <p>
                          <span className="mono">{question.key}</span> · {question.text}
                        </p>
                        <p className="meta">
                          {kindWord(question.kind)} · Posición {question.position}
                          {question.required ? ' · Obligatoria' : ''}
                          {question.active ? '' : ' · Inactiva'}
                        </p>
                      </div>
                      {draft ? (
                        <button
                          type="button"
                          className="link"
                          onClick={() =>
                            setEditing({
                              id: question.id,
                              text: question.text,
                              position: question.position,
                              required: question.required,
                              active: question.active,
                            })
                          }
                        >
                          Editar
                        </button>
                      ) : null}
                    </div>

                    {editing?.id === question.id ? (
                      <div className="inline-fields">
                        <Field
                          label="Texto"
                          type="text"
                          value={editing.text}
                          onChange={(value) => setEditing({ ...editing, text: value })}
                          autoComplete="off"
                          disabled={busy}
                        />
                        <label className="field__label">
                          Posición
                          <input
                            className="field__input"
                            type="number"
                            min={1}
                            value={editing.position}
                            onChange={(event) => setEditing({ ...editing, position: Number(event.target.value) })}
                            disabled={busy}
                          />
                        </label>
                        <label className="field__label">
                          <input
                            type="checkbox"
                            checked={editing.required}
                            onChange={(event) => setEditing({ ...editing, required: event.target.checked })}
                            disabled={busy}
                          />{' '}
                          Obligatoria
                        </label>
                        <label className="field__label">
                          <input
                            type="checkbox"
                            checked={editing.active}
                            onChange={(event) => setEditing({ ...editing, active: event.target.checked })}
                            disabled={busy}
                          />{' '}
                          Activa
                        </label>
                        <Button loading={busy} onClick={() => void saveQuestion(question)}>
                          Guardar
                        </Button>
                        <Button variant="quiet" onClick={() => setEditing(null)}>
                          Cancelar
                        </Button>
                      </div>
                    ) : null}

                    <ul className="health-options">
                      {question.options.map((option) => (
                        <li key={option.id} className="health-option">
                          <span className="mono">{option.key}</span>
                          {draft ? (
                            <>
                              <input
                                className="field__input"
                                aria-label={`Etiqueta de ${option.key}`}
                                value={optionLabels[option.id] ?? option.label}
                                onChange={(event) =>
                                  setOptionLabels((current) => ({ ...current, [option.id]: event.target.value }))
                                }
                                disabled={busy}
                              />
                              <Button
                                variant="quiet"
                                loading={busy}
                                onClick={() => void saveOption(option.id, optionLabels[option.id] ?? option.label)}
                              >
                                Guardar
                              </Button>
                            </>
                          ) : (
                            <span>{option.label}</span>
                          )}
                        </li>
                      ))}
                    </ul>

                    {draft && question.kind === 'single_choice' ? (
                      <div className="inline-fields">
                        <Field
                          label="Opción nueva"
                          type="text"
                          value={optionDrafts[question.id] ?? ''}
                          onChange={(value) => setOptionDrafts((current) => ({ ...current, [question.id]: value }))}
                          autoComplete="off"
                          disabled={busy}
                        />
                        <Button loading={busy} onClick={() => void addOption(question)}>
                          Agregar opción
                        </Button>
                      </div>
                    ) : null}
                  </li>
                ))}
              </ol>
            )}
          </section>
        </>
      ) : null}
    </article>
  )
}

function statusWord(status: string): string {
  switch (status) {
    case 'published':
      return 'Publicada'
    case 'retired':
      return 'Retirada'
    default:
      return 'Borrador'
  }
}

function kindWord(kind: string): string {
  switch (kind) {
    case 'single_choice':
      return 'Una opción'
    case 'boolean':
      return 'Sí o no'
    case 'number':
      return 'Número'
    default:
      return 'Texto'
  }
}
