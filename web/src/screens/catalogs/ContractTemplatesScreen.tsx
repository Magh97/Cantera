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
import { contractTypeLabel } from '../../i18n/labels'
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
          <h1>Plantillas de contrato</h1>
          <p className="meta">
            El texto base de cada tipo de contrato. El contrato firmado se registra contra una de
            estas plantillas.
          </p>
        </div>
        <div className="row-actions">
          <Button variant="quiet" onClick={() => start(null)}>
            Nueva plantilla
          </Button>
        </div>
      </header>

      <CatalogsNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'CONFLICT'
              ? 'Ya existe una plantilla con ese nombre.'
              : 'No se pudieron leer o guardar las plantillas de contrato.'
          }
        />
      ) : null}

      <table className="table">
        <caption className="visually-hidden">Plantillas de contrato del tenant</caption>
        <thead>
          <tr>
            <th scope="col">Nombre</th>
            <th scope="col">Tipo</th>
            <th scope="col">Estado</th>
            <th scope="col">Acciones</th>
          </tr>
        </thead>
        <tbody>
          {templates.map((template) => (
            <tr key={template.id}>
              <td>{template.name}</td>
              <td>{contractTypeLabel(template.contractType)}</td>
              <td>
                {template.active ? (
                  <span className="chip chip--open">Activa</span>
                ) : (
                  <span className="chip chip--paused">Retirada</span>
                )}
              </td>
              <td>
                <button type="button" className="link" onClick={() => start(template)}>
                  Editar
                </button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>

      <form className="form" onSubmit={save}>
        <h2>{editing ? `Editar «${editing.name}»` : 'Nueva plantilla'}</h2>
        <div className="form__row">
          <Field label="Nombre" type="text" value={name} onChange={setName} autoComplete="off" />
          <div className="field">
            <label className="field__label" htmlFor="template-type">
              Tipo de contrato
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
            Cuerpo de la plantilla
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
            <span>Activa</span>
          </label>
        ) : null}

        <div className="form__actions">
          <Button type="submit" loading={busy}>
            {editing ? 'Guardar plantilla' : 'Crear plantilla'}
          </Button>
          {editing ? (
            <Button variant="quiet" onClick={() => start(null)}>
              Cancelar
            </Button>
          ) : null}
        </div>
      </form>
    </article>
  )
}
