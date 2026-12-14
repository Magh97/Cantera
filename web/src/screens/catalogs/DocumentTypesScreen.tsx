import { useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import { createDocumentType, listDocumentTypes, type DocumentType } from '../../api/publications'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { Table } from '../../components/Table'
import { t } from '../../i18n/language'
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
          <h1>{t('Tipos de documento', 'Document types')}</h1>
          <p className="meta">
            {t(
              'Lo que se le pide a alguien antes de firmar. Cada plantilla de puesto elige los suyos y marca cuáles son obligatorios.',
              'What someone is asked for before signing. Each job template chooses its own and marks which ones are mandatory.',
            )}
          </p>
        </div>
      </header>

      <CatalogsNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={t(
            'No se pudieron leer o guardar los tipos de documento.',
            'The document types could not be read or saved.',
          )}
        />
      ) : null}

      <Table>
        <caption className="visually-hidden">{t('Tipos de documento de contratación', 'Hiring document types')}</caption>
        <thead>
          <tr>
            <th scope="col">{t('Clave', 'Key')}</th>
            <th scope="col">{t('Nombre', 'Name')}</th>
            <th scope="col">{t('Origen', 'Source')}</th>
            <th scope="col" className="table__number">{t('Plantillas que lo piden', 'Templates that require it')}</th>
          </tr>
        </thead>
        <tbody>
          {types.map((type) => (
            <tr key={type.id}>
              <td className="mono">{type.key}</td>
              <td>{type.name}</td>
              <td>{type.builtin ? t('Del sistema', 'Built-in') : t('Propio', 'Custom')}</td>
              <td className="table__number mono">
                {type.templateCount}
                {type.templateCount > 0 ? <span className="tag">{t('en uso', 'in use')}</span> : null}
              </td>
            </tr>
          ))}
        </tbody>
      </Table>

      <form className="form" onSubmit={add}>
        <h2>{t('Agregar un tipo propio', 'Add a custom type')}</h2>
        <div className="form__row">
          <Field label={t('Clave', 'Key')} type="text" value={key} onChange={setKey} autoComplete="off" />
          <Field label={t('Nombre', 'Name')} type="text" value={name} onChange={setName} autoComplete="off" />
        </div>
        <div className="form__actions">
          <Button type="submit" loading={busy}>
            {t('Agregar tipo', 'Add type')}
          </Button>
        </div>
      </form>
    </article>
  )
}
