import { useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import { createDocumentType, listDocumentTypes, type DocumentType } from '../../api/publications'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { CatalogsNav } from './CatalogsNav'

/**
 * UI.md section 6: a type a template uses cannot be deleted, only deactivated. The "en uso" column
 * is that rule made visible before somebody clicks.
 */
export function DocumentTypesScreen() {
  const [types, setTypes] = useState<DocumentType[]>([])
  const [key, setKey] = useState('')
  const [name, setName] = useState('')
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    listDocumentTypes(currentToken())
      .then(setTypes)
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }, [])

  async function add(event: React.FormEvent) {
    event.preventDefault()
    setBusy(true)
    setFailure(null)

    try {
      await createDocumentType(currentToken(), key, name)
      setTypes(await listDocumentTypes(currentToken()))
      setKey('')
      setName('')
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
          <h1>Tipos de documento</h1>
          <p className="meta">
            Lo que se le pide a alguien antes de firmar. Cada plantilla de puesto elige los suyos y
            marca cuáles son obligatorios.
          </p>
        </div>
      </header>

      <CatalogsNav />

      {failure ? <ErrorNotice failure={failure} message="No se pudieron leer o guardar los tipos de documento." /> : null}

      <table className="table">
        <caption className="visually-hidden">Tipos de documento de contratación</caption>
        <thead>
          <tr>
            <th scope="col">Clave</th>
            <th scope="col">Nombre</th>
            <th scope="col">Origen</th>
            <th scope="col" className="table__number">Plantillas que lo piden</th>
          </tr>
        </thead>
        <tbody>
          {types.map((type) => (
            <tr key={type.id}>
              <td className="mono">{type.key}</td>
              <td>{type.name}</td>
              <td>{type.builtin ? 'Del sistema' : 'Propio'}</td>
              <td className="table__number mono">
                {type.templateCount}
                {type.templateCount > 0 ? <span className="tag">en uso</span> : null}
              </td>
            </tr>
          ))}
        </tbody>
      </table>

      <form className="form" onSubmit={add}>
        <h2>Agregar un tipo propio</h2>
        <div className="form__row">
          <Field label="Clave" type="text" value={key} onChange={setKey} autoComplete="off" />
          <Field label="Nombre" type="text" value={name} onChange={setName} autoComplete="off" />
        </div>
        <div className="form__actions">
          <Button type="submit" loading={busy}>
            Agregar tipo
          </Button>
        </div>
      </form>
    </article>
  )
}
