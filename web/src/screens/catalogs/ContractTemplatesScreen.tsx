import { useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import {
  createContractTemplate,
  listContractTemplates,
  updateContractTemplate,
  type ContractTemplate,
} from '../../api/contractTemplates'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { Table } from '../../components/Table'
import { contractTypeLabel } from '../../i18n/labels'
import { t } from '../../i18n/language'
import { CatalogsNav } from './CatalogsNav'

const types = ['permanent', 'temporary', 'internship', 'other'] as const

/**
 * V2-070. The contract templates RH edits: the body is the tenant's own wording, the type keeps it
 * aligned with the offer, and a retired template stays readable for the contracts that named it.
 */
export function ContractTemplatesScreen() {
  const [templates, setTemplates] = useState<ContractTemplate[]>([])
  const [editing, setEditing] = useState<ContractTemplate | null>(null)
  const [name, setName] = useState('')
  const [contractType, setContractType] = useState<string>('permanent')
  const [body, setBody] = useState('')
  const [active, setActive] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    listContractTemplates(currentToken())
      .then(setTemplates)
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }, [])

  function start(template: ContractTemplate | null) {
    setEditing(template)
    setName(template?.name ?? '')
    setContractType(template?.contractType ?? 'permanent')
    setBody(template?.body ?? '')
    setActive(template?.active ?? true)
    setFailure(null)
  }

  async function save(event: React.FormEvent) {
    event.preventDefault()
    setBusy(true)
    setFailure(null)

    try {
      if (editing) {
        await updateContractTemplate(currentToken(), editing.id, {
          name,
          contractType,
          body,
          active,
        })
      } else {
        await createContractTemplate(currentToken(), { name, contractType, body })
      }

      setTemplates(await listContractTemplates(currentToken()))
      start(null)
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Plantillas de contrato', 'Contract templates')}</h1>
          <p className="meta">
            {t(
              'El texto base de cada tipo de contrato. El contrato firmado se registra contra una de estas plantillas.',
              'The base text for each contract type. A signed contract is recorded against one of these templates.',
            )}
          </p>
        </div>
        <div className="row-actions">
          <Button variant="quiet" onClick={() => start(null)}>
            {t('Nueva plantilla', 'New template')}
          </Button>
        </div>
      </header>

      <CatalogsNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'CONFLICT'
              ? t('Ya existe una plantilla con ese nombre.', 'A template with that name already exists.')
              : t(
                  'No se pudieron leer o guardar las plantillas de contrato.',
                  'The contract templates could not be read or saved.',
                )
          }
        />
      ) : null}

      <Table>
        <caption className="visually-hidden">{t('Plantillas de contrato del tenant', 'Tenant contract templates')}</caption>
        <thead>
          <tr>
            <th scope="col">{t('Nombre', 'Name')}</th>
            <th scope="col">{t('Tipo', 'Type')}</th>
            <th scope="col">{t('Estado', 'Status')}</th>
            <th scope="col">{t('Acciones', 'Actions')}</th>
          </tr>
        </thead>
        <tbody>
          {templates.map((template) => (
            <tr key={template.id}>
              <td>{template.name}</td>
              <td>{contractTypeLabel(template.contractType)}</td>
              <td>
                {template.active ? (
                  <span className="chip chip--open">{t('Activa', 'Active')}</span>
                ) : (
                  <span className="chip chip--paused">{t('Retirada', 'Retired')}</span>
                )}
              </td>
              <td>
                <button type="button" className="link" onClick={() => start(template)}>
                  {t('Editar', 'Edit')}
                </button>
              </td>
            </tr>
          ))}
        </tbody>
      </Table>

      <form className="form" onSubmit={save}>
        <h2>
          {editing
            ? t(`Editar «${editing.name}»`, `Edit “${editing.name}”`)
            : t('Nueva plantilla', 'New template')}
        </h2>
        <div className="form__row">
          <Field label={t('Nombre', 'Name')} type="text" value={name} onChange={setName} autoComplete="off" />
          <div className="field">
            <label className="field__label" htmlFor="template-type">
              {t('Tipo de contrato', 'Contract type')}
            </label>
            <select
              id="template-type"
              className="field__input"
              value={contractType}
              onChange={(event) => setContractType(event.target.value)}
            >
              {types.map((type) => (
                <option key={type} value={type}>
                  {contractTypeLabel(type)}
                </option>
              ))}
            </select>
          </div>
        </div>

        <div className="field">
          <label className="field__label" htmlFor="template-body">
            {t('Cuerpo de la plantilla', 'Template body')}
          </label>
          <textarea
            id="template-body"
            className="field__input field__textarea"
            rows={6}
            value={body}
            onChange={(event) => setBody(event.target.value)}
          />
        </div>

        {editing ? (
          <label className="portal__choice">
            <input
              type="checkbox"
              checked={active}
              onChange={(event) => setActive(event.target.checked)}
            />
            <span>{t('Activa', 'Active')}</span>
          </label>
        ) : null}

        <div className="form__actions">
          <Button type="submit" loading={busy}>
            {editing ? t('Guardar plantilla', 'Save template') : t('Crear plantilla', 'Create template')}
          </Button>
          {editing ? (
            <Button variant="quiet" onClick={() => start(null)}>
              {t('Cancelar', 'Cancel')}
            </Button>
          ) : null}
        </div>
      </form>
    </article>
  )
}
