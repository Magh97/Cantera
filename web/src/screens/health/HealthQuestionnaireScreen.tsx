import { useEffect, useState, type FormEvent } from 'react'
import {
  addHealthCondition,
  addHealthOption,
  addHealthQuestion,
  createHealthDraft,
  createHealthRule,
  getHealthQuestionnaire,
  listHealthQuestionnaires,
  listHealthRules,
  previewHealthRules,
  publishHealthQuestionnaire,
  removeHealthCondition,
  retireHealthQuestionnaire,
  updateHealthOption,
  updateHealthQuestion,
  updateHealthRule,
  type HealthQuestion,
  type HealthQuestionnaire,
  type HealthRule,
  type HealthRulePreview,
} from '../../api/health'
import { ApiFailure } from '../../api/client'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { Table } from '../../components/Table'
import { t } from '../../i18n/language'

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
  const [rules, setRules] = useState<HealthRule[]>([])
  const [ruleDraft, setRuleDraft] = useState({
    key: '',
    name: '',
    questionId: '',
    optionId: '',
    procedureKey: '',
    priority: 'medium',
    alertText: '',
  })
  const [editingRule, setEditingRule] = useState<HealthRule | null>(null)
  const [preview, setPreview] = useState<{ ruleId: string; items: HealthRulePreview[] } | null>(null)
  const [conditionDraft, setConditionDraft] = useState<{
    questionId: string
    parentQuestionId: string
    parentOptionId: string
    effect: string
  } | null>(null)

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
    setRules(await listHealthRules(token))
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

  async function addCondition() {
    if (!conditionDraft) {
      return
    }

    await run(() =>
      addHealthCondition(currentToken(), conditionDraft.questionId, {
        parentQuestionId: conditionDraft.parentQuestionId,
        parentOptionId: conditionDraft.parentOptionId,
        effect: conditionDraft.effect,
      }),
    )
    setConditionDraft(null)
  }

  async function removeCondition(conditionId: string) {
    await run(() => removeHealthCondition(currentToken(), conditionId))
  }

  async function addRule(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true)
    setFailure(null)

    try {
      await createHealthRule(currentToken(), {
        key: ruleDraft.key,
        name: ruleDraft.name,
        questionId: ruleDraft.questionId,
        optionId: ruleDraft.optionId,
        procedureKey: ruleDraft.procedureKey,
        priority: ruleDraft.priority,
        alertText: ruleDraft.alertText,
      })
      await refreshList()
      setRuleDraft({ key: '', name: '', questionId: '', optionId: '', procedureKey: '', priority: 'medium', alertText: '' })
    } catch (error) {
      show(error)
    } finally {
      setBusy(false)
    }
  }

  async function saveRule() {
    if (!editingRule) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      await updateHealthRule(currentToken(), editingRule.id, {
        key: editingRule.key,
        name: editingRule.name,
        procedureKey: editingRule.procedureKey,
        priority: editingRule.priority,
        alertText: editingRule.alertText ?? '',
      })
      setEditingRule(null)
      await refreshList()
    } catch (error) {
      show(error)
    } finally {
      setBusy(false)
    }
  }

  async function toggleRule(rule: HealthRule) {
    setBusy(true)
    setFailure(null)

    try {
      await updateHealthRule(currentToken(), rule.id, { active: !rule.active })
      await refreshList()
    } catch (error) {
      show(error)
    } finally {
      setBusy(false)
    }
  }

  async function runPreview(rule: HealthRule) {
    setFailure(null)

    try {
      const items = await previewHealthRules(currentToken(), rule.questionId, rule.optionId)
      setPreview({ ruleId: rule.id, items })
    } catch (error) {
      show(error)
    }
  }

  const draft = selected?.status === 'draft'
  const ruleQuestion = selected?.questions.find((question) => question.id === ruleDraft.questionId) ?? null

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Cuestionario de salud', 'Health questionnaire')}</h1>
          <p className="meta">
            {t(
              'Una versión publicada no se edita. Publicar la siguiente retira la anterior y el portal empieza a pedirla.',
              'A published version cannot be edited. Publishing the next one retires the previous one and the portal starts asking for it.',
            )}
          </p>
        </div>
        <div className="row-actions">
          <Button loading={busy} onClick={() => void run(() => createHealthDraft(currentToken()))}>
            {t('Nueva versión', 'New version')}
          </Button>
          {selected?.status === 'draft' ? (
            <Button loading={busy} onClick={() => void run(() => publishHealthQuestionnaire(currentToken(), selected.id))}>
              {t('Publicar', 'Publish')}
            </Button>
          ) : null}
          {selected?.status === 'published' ? (
            <Button
              variant="quiet"
              loading={busy}
              onClick={() => void run(() => retireHealthQuestionnaire(currentToken(), selected.id))}
            >
              {t('Retirar', 'Retire')}
            </Button>
          ) : null}
        </div>
      </header>

      {failure ? (
        <ErrorNotice failure={failure} message={t('No se pudo guardar el cuestionario.', 'Could not save the questionnaire.')} />
      ) : null}

      <section className="panel" aria-labelledby="versions-title">
        <h2 id="versions-title">{t('Versiones', 'Versions')}</h2>
        {versions.length === 0 ? (
          <p className="empty">{t('Todavía no hay una versión. Crea la primera.', 'There is no version yet. Create the first one.')}</p>
        ) : (
          <Table>
            <thead>
              <tr>
                <th scope="col">{t('Versión', 'Version')}</th>
                <th scope="col">{t('Estado', 'Status')}</th>
                <th scope="col">{t('Publicada', 'Published')}</th>
                <th scope="col">{t('Acciones', 'Actions')}</th>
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
                      {t('Abrir', 'Open')}
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </Table>
        )}
      </section>

      {selected ? (
        <>
          <section className="panel" aria-labelledby="questions-title">
            <h2 id="questions-title">{t('Versión', 'Version')} {selected.version}</h2>
            <p className="meta">{selected.questions.length} {t('preguntas', 'questions')} · {statusWord(selected.status)}</p>

            {draft ? (
              <form className="inline-fields" onSubmit={addQuestion}>
                <Field label={t('Pregunta nueva', 'New question')} type="text" value={questionText} onChange={setQuestionText} autoComplete="off" disabled={busy} />
                <div className="field">
                  <label className="field__label" htmlFor="health-kind">{t('Tipo', 'Type')}</label>
                  <select
                    id="health-kind"
                    className="field__input"
                    value={questionKind}
                    onChange={(event) => setQuestionKind(event.target.value)}
                    disabled={busy}
                  >
                    <option value="text">{t('Texto', 'Text')}</option>
                    <option value="single_choice">{t('Una opción', 'One option')}</option>
                    <option value="boolean">{t('Sí o no', 'Yes or no')}</option>
                    <option value="number">{t('Número', 'Number')}</option>
                  </select>
                </div>
                <label className="field__label">
                  <input
                    type="checkbox"
                    checked={questionRequired}
                    onChange={(event) => setQuestionRequired(event.target.checked)}
                    disabled={busy}
                  />{' '}
                  {t('Obligatoria', 'Required')}
                </label>
                <Button type="submit" loading={busy}>
                  {t('Agregar pregunta', 'Add question')}
                </Button>
              </form>
            ) : null}

            {selected.questions.length === 0 ? (
              <p className="empty">{t('La versión no tiene preguntas.', 'The version has no questions.')}</p>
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
                          {kindWord(question.kind)} · {t('Posición', 'Position')} {question.position}
                          {question.required ? t(' · Obligatoria', ' · Required') : ''}
                          {question.active ? '' : t(' · Inactiva', ' · Inactive')}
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
                          {t('Editar', 'Edit')}
                        </button>
                      ) : null}
                    </div>

                    {editing?.id === question.id ? (
                      <div className="inline-fields">
                        <Field
                          label={t('Texto', 'Text')}
                          type="text"
                          value={editing.text}
                          onChange={(value) => setEditing({ ...editing, text: value })}
                          autoComplete="off"
                          disabled={busy}
                        />
                        <label className="field__label">
                          {t('Posición', 'Position')}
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
                          {t('Obligatoria', 'Required')}
                        </label>
                        <label className="field__label">
                          <input
                            type="checkbox"
                            checked={editing.active}
                            onChange={(event) => setEditing({ ...editing, active: event.target.checked })}
                            disabled={busy}
                          />{' '}
                          {t('Activa', 'Active')}
                        </label>
                        <Button loading={busy} onClick={() => void saveQuestion(question)}>
                          {t('Guardar', 'Save')}
                        </Button>
                        <Button variant="quiet" onClick={() => setEditing(null)}>
                          {t('Cancelar', 'Cancel')}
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
                                aria-label={t(`Etiqueta de ${option.key}`, `Label for ${option.key}`)}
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
                                {t('Guardar', 'Save')}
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
                          label={t('Opción nueva', 'New option')}
                          type="text"
                          value={optionDrafts[question.id] ?? ''}
                          onChange={(value) => setOptionDrafts((current) => ({ ...current, [question.id]: value }))}
                          autoComplete="off"
                          disabled={busy}
                        />
                        <Button loading={busy} onClick={() => void addOption(question)}>
                          {t('Agregar opción', 'Add option')}
                        </Button>
                      </div>
                    ) : null}

                    {selected.conditions.filter((condition) => condition.questionId === question.id).length > 0 ? (
                      <ul className="health-options">
                        {selected.conditions
                          .filter((condition) => condition.questionId === question.id)
                          .map((condition) => {
                            const parent = selected.questions.find((row) => row.id === condition.parentQuestionId)
                            const option = parent?.options.find((row) => row.id === condition.parentOptionId)
                            return (
                              <li className="health-option" key={condition.id}>
                                <span className="meta">
                                  {t('Si', 'If')} {parent?.text ?? '—'} = {option?.label ?? '—'} →{' '}
                                  {condition.effect === 'required' ? t('obligatoria', 'required') : t('visible', 'visible')}
                                </span>
                                {draft ? (
                                  <button type="button" className="link" onClick={() => void removeCondition(condition.id)}>
                                    {t('Quitar', 'Remove')}
                                  </button>
                                ) : null}
                              </li>
                            )
                          })}
                      </ul>
                    ) : null}

                    {draft ? (
                      <Button
                        variant="quiet"
                        onClick={() =>
                          setConditionDraft({
                            questionId: question.id,
                            parentQuestionId: '',
                            parentOptionId: '',
                            effect: 'visible',
                          })
                        }
                      >
                        {t('Agregar condición', 'Add condition')}
                      </Button>
                    ) : null}

                    {conditionDraft?.questionId === question.id ? (
                      <div className="inline-fields">
                        <div className="field">
                          <label className="field__label" htmlFor={`parent-${question.id}`}>{t('Pregunta padre', 'Parent question')}</label>
                          <select
                            id={`parent-${question.id}`}
                            className="field__input"
                            value={conditionDraft.parentQuestionId}
                            onChange={(event) =>
                              setConditionDraft({ ...conditionDraft, parentQuestionId: event.target.value, parentOptionId: '' })
                            }
                            disabled={busy}
                          >
                            <option value="">{t('Elegir pregunta', 'Choose a question')}</option>
                            {selected.questions
                              .filter((row) => row.id !== question.id)
                              .map((row) => (
                                <option key={row.id} value={row.id}>{row.text}</option>
                              ))}
                          </select>
                        </div>
                        <div className="field">
                          <label className="field__label" htmlFor={`parent-option-${question.id}`}>{t('Opción padre', 'Parent option')}</label>
                          <select
                            id={`parent-option-${question.id}`}
                            className="field__input"
                            value={conditionDraft.parentOptionId}
                            onChange={(event) => setConditionDraft({ ...conditionDraft, parentOptionId: event.target.value })}
                            disabled={busy}
                          >
                            <option value="">{t('Elegir opción', 'Choose an option')}</option>
                            {(selected.questions.find((row) => row.id === conditionDraft.parentQuestionId)?.options ?? []).map((row) => (
                              <option key={row.id} value={row.id}>{row.label}</option>
                            ))}
                          </select>
                        </div>
                        <div className="field">
                          <label className="field__label" htmlFor={`effect-${question.id}`}>{t('Efecto', 'Effect')}</label>
                          <select
                            id={`effect-${question.id}`}
                            className="field__input"
                            value={conditionDraft.effect}
                            onChange={(event) => setConditionDraft({ ...conditionDraft, effect: event.target.value })}
                            disabled={busy}
                          >
                            <option value="visible">{t('Visible', 'Visible')}</option>
                            <option value="required">{t('Obligatoria', 'Required')}</option>
                          </select>
                        </div>
                        <Button loading={busy} onClick={() => void addCondition()}>{t('Agregar', 'Add')}</Button>
                        <Button variant="quiet" onClick={() => setConditionDraft(null)}>{t('Cancelar', 'Cancel')}</Button>
                      </div>
                    ) : null}
                  </li>
                ))}
              </ol>
            )}
          </section>

          <section className="panel" aria-labelledby="rules-title">
            <h2 id="rules-title">{t('Reglas por respuesta', 'Rules per answer')}</h2>
            <p className="meta">
              {t(
                'Cada regla abre un procedimiento con prioridad y alerta. Las reglas iniciales son alergia, Infonavit y Fonacot; se pueden editar, desactivar o ampliar.',
                'Each rule opens a procedure with a priority and an alert. The initial rules are allergy, Infonavit and Fonacot; they can be edited, deactivated or extended.',
              )}
            </p>

            <form className="inline-fields" onSubmit={addRule}>
              <Field label={t('Clave', 'Key')} type="text" value={ruleDraft.key} onChange={(value) => setRuleDraft({ ...ruleDraft, key: value })} autoComplete="off" disabled={busy} />
              <Field label={t('Nombre', 'Name')} type="text" value={ruleDraft.name} onChange={(value) => setRuleDraft({ ...ruleDraft, name: value })} autoComplete="off" disabled={busy} />
              <div className="field">
                <label className="field__label" htmlFor="rule-question">{t('Pregunta', 'Question')}</label>
                <select
                  id="rule-question"
                  className="field__input"
                  value={ruleDraft.questionId}
                  onChange={(event) => setRuleDraft({ ...ruleDraft, questionId: event.target.value, optionId: '' })}
                  disabled={busy}
                >
                  <option value="">{t('Elegir pregunta', 'Choose a question')}</option>
                  {selected.questions.map((question) => (
                    <option key={question.id} value={question.id}>{question.text}</option>
                  ))}
                </select>
              </div>
              <div className="field">
                <label className="field__label" htmlFor="rule-option">{t('Opción', 'Option')}</label>
                <select
                  id="rule-option"
                  className="field__input"
                  value={ruleDraft.optionId}
                  onChange={(event) => setRuleDraft({ ...ruleDraft, optionId: event.target.value })}
                  disabled={busy || !ruleQuestion}
                >
                  <option value="">{t('Elegir opción', 'Choose an option')}</option>
                  {(ruleQuestion?.options ?? []).map((option) => (
                    <option key={option.id} value={option.id}>{option.label}</option>
                  ))}
                </select>
              </div>
              <Field label={t('Procedimiento', 'Procedure')} type="text" value={ruleDraft.procedureKey} onChange={(value) => setRuleDraft({ ...ruleDraft, procedureKey: value })} autoComplete="off" disabled={busy} />
              <div className="field">
                <label className="field__label" htmlFor="rule-priority">{t('Prioridad', 'Priority')}</label>
                <select
                  id="rule-priority"
                  className="field__input"
                  value={ruleDraft.priority}
                  onChange={(event) => setRuleDraft({ ...ruleDraft, priority: event.target.value })}
                  disabled={busy}
                >
                  <option value="low">{t('Baja', 'Low')}</option>
                  <option value="medium">{t('Media', 'Medium')}</option>
                  <option value="high">{t('Alta', 'High')}</option>
                </select>
              </div>
              <Field label={t('Alerta', 'Alert')} type="text" value={ruleDraft.alertText} onChange={(value) => setRuleDraft({ ...ruleDraft, alertText: value })} autoComplete="off" disabled={busy} />
              <Button type="submit" loading={busy}>{t('Agregar regla', 'Add rule')}</Button>
            </form>

            {rules.length === 0 ? (
              <p className="empty">{t('No hay reglas.', 'There are no rules.')}</p>
            ) : (
              <Table>
                <thead>
                  <tr>
                    <th scope="col">{t('Regla', 'Rule')}</th>
                    <th scope="col">{t('Pregunta / opción', 'Question / option')}</th>
                    <th scope="col">{t('Procedimiento', 'Procedure')}</th>
                    <th scope="col">{t('Prioridad', 'Priority')}</th>
                    <th scope="col">{t('Estado', 'Status')}</th>
                    <th scope="col">{t('Acciones', 'Actions')}</th>
                  </tr>
                </thead>
                <tbody>
                  {rules.map((rule) => (
                    <tr key={rule.id}>
                      <td>
                        {rule.name}
                        <span className="meta"> · {rule.key}</span>
                      </td>
                      <td>
                        {rule.questionText}
                        <span className="meta"> · {rule.optionLabel}</span>
                      </td>
                      <td className="mono">{rule.procedureKey}</td>
                      <td>{priorityWord(rule.priority)}</td>
                      <td>{rule.active ? t('Activa', 'Active') : t('Inactiva', 'Inactive')}</td>
                      <td>
                        <div className="row-actions">
                          <button type="button" className="link" onClick={() => setEditingRule(rule)}>
                            {t('Editar', 'Edit')}
                          </button>
                          <button type="button" className="link" onClick={() => void runPreview(rule)}>
                            {t('Probar', 'Test')}
                          </button>
                          <button type="button" className="link" onClick={() => void toggleRule(rule)}>
                            {rule.active ? t('Desactivar', 'Deactivate') : t('Activar', 'Activate')}
                          </button>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </Table>
            )}

            {editingRule ? (
              <div className="inline-fields">
                <Field label={t('Clave', 'Key')} type="text" value={editingRule.key} onChange={(value) => setEditingRule({ ...editingRule, key: value })} autoComplete="off" disabled={busy} />
                <Field label={t('Nombre', 'Name')} type="text" value={editingRule.name} onChange={(value) => setEditingRule({ ...editingRule, name: value })} autoComplete="off" disabled={busy} />
                <Field label={t('Procedimiento', 'Procedure')} type="text" value={editingRule.procedureKey} onChange={(value) => setEditingRule({ ...editingRule, procedureKey: value })} autoComplete="off" disabled={busy} />
                <div className="field">
                  <label className="field__label" htmlFor="edit-rule-priority">{t('Prioridad', 'Priority')}</label>
                  <select
                    id="edit-rule-priority"
                    className="field__input"
                    value={editingRule.priority}
                    onChange={(event) => setEditingRule({ ...editingRule, priority: event.target.value })}
                    disabled={busy}
                  >
                    <option value="low">{t('Baja', 'Low')}</option>
                    <option value="medium">{t('Media', 'Medium')}</option>
                    <option value="high">{t('Alta', 'High')}</option>
                  </select>
                </div>
                <Field label={t('Alerta', 'Alert')} type="text" value={editingRule.alertText ?? ''} onChange={(value) => setEditingRule({ ...editingRule, alertText: value })} autoComplete="off" disabled={busy} />
                <Button loading={busy} onClick={() => void saveRule()}>{t('Guardar regla', 'Save rule')}</Button>
                <Button variant="quiet" onClick={() => setEditingRule(null)}>{t('Cancelar', 'Cancel')}</Button>
              </div>
            ) : null}

            {preview ? (
              <div className="panel" aria-live="polite">
                <p className="meta">{t('Vista previa de la regla', 'Preview of rule')} {preview.ruleId.slice(0, 8)}</p>
                {preview.items.length === 0 ? (
                  <p className="empty">{t('La regla no abre procedimientos con esa respuesta.', 'The rule opens no procedures with that answer.')}</p>
                ) : (
                  <ul className="health-options">
                    {preview.items.map((item) => (
                      <li className="health-option" key={item.ruleId}>
                        <span className="mono">{item.procedureKey}</span>
                        <span>{priorityWord(item.priority)}</span>
                        <span className="meta">{item.alertText ?? ''}</span>
                      </li>
                    ))}
                  </ul>
                )}
              </div>
            ) : null}
          </section>
        </>
      ) : null}
    </article>
  )
}

function statusWord(status: string): string {
  switch (status) {
    case 'published':
      return t('Publicada', 'Published')
    case 'retired':
      return t('Retirada', 'Retired')
    default:
      return t('Borrador', 'Draft')
  }
}

function kindWord(kind: string): string {
  switch (kind) {
    case 'single_choice':
      return t('Una opción', 'One option')
    case 'boolean':
      return t('Sí o no', 'Yes or no')
    case 'number':
      return t('Número', 'Number')
    default:
      return t('Texto', 'Text')
  }
}

function priorityWord(priority: string): string {
  switch (priority) {
    case 'high':
      return t('Alta', 'High')
    case 'low':
      return t('Baja', 'Low')
    default:
      return t('Media', 'Medium')
  }
}
