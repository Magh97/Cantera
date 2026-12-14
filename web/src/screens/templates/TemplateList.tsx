import { useEffect, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiFailure } from '../../api/client'
import { listTemplates, type JobTemplate } from '../../api/catalogs'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { money } from '../../i18n/labels'
import { t } from '../../i18n/language'
import { CatalogsNav } from '../catalogs/CatalogsNav'

type LoadState =
  | { status: 'loading' }
  | { status: 'ready'; templates: JobTemplate[] }
  | { status: 'error'; failure: ApiFailure }

/**
 * UI.md section 6. The list shows the version, the band and how many documents the template asks
 * for. Vacancy counts arrive with 0.1.3, when a vacancy can cite a template; inventing a zero here
 * would be a column that always says nothing.
 */
export function TemplateList() {
  const [state, setState] = useState<LoadState>({ status: 'loading' })
  const navigate = useNavigate()

  useEffect(() => {
    let alive = true

    listTemplates(currentToken())
      .then((templates) => alive && setState({ status: 'ready', templates }))
      .catch((failure) => alive && setState({ status: 'error', failure }))

    return () => {
      alive = false
    }
  }, [])

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Plantillas de puesto', 'Job templates')}</h1>
          <p className="meta">
            {t(
              'Lo que un puesto es, cuánto paga y qué se le pide. Una vacante se publica desde aquí.',
              'What a job is, what it pays and what it requires. A vacancy is published from here.',
            )}
          </p>
        </div>
        <Button onClick={() => navigate('/catalogos/plantillas/nueva')}>{t('Nueva plantilla', 'New template')}</Button>
      </header>

      {state.status === 'loading' ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--title" />
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      <CatalogsNav />

      {state.status === 'error' ? (
        <ErrorNotice
          failure={state.failure}
          message={
            state.failure.code === 'NETWORK_UNREACHABLE'
              ? t('Sin conexión con el servidor. Revisa que el servicio esté encendido.', 'No connection to the server. Check that the service is running.')
              : t('No se pudo leer el catálogo de plantillas.', 'The template catalogue could not be read.')
          }
        />
      ) : null}

      {state.status === 'ready' && state.templates.length === 0 ? (
        <div className="empty">
          <p>
            {t(
              'Todavía no hay plantillas. La primera define un puesto, su banda y sus responsabilidades, y de ella sale el texto que se publica.',
              'There are no templates yet. The first one defines a job, its band and its responsibilities, and the published text comes from it.',
            )}
          </p>
          <Button variant="quiet" onClick={() => navigate('/catalogos/plantillas/nueva')}>
            {t('Crear la primera plantilla', 'Create the first template')}
          </Button>
        </div>
      ) : null}

      {state.status === 'ready' && state.templates.length > 0 ? (
        <Table>
          <caption className="visually-hidden">{t('Plantillas de puesto vigentes', 'Current job templates')}</caption>
          <thead>
            <tr>
              <th scope="col">{t('Plantilla', 'Template')}</th>
              <th scope="col">{t('Puesto', 'Job')}</th>
              <th scope="col" className="table__number">{t('Banda', 'Band')}</th>
              <th scope="col" className="table__number">{t('Versión', 'Version')}</th>
              <th scope="col" className="table__number">{t('Documentos', 'Documents')}</th>
            </tr>
          </thead>
          <tbody>
            {state.templates.map((template) => (
              <tr key={template.id}>
                <td>
                  <Link to={`/catalogos/plantillas/${template.id}`}>{template.name}</Link>
                </td>
                <td>{template.positionTitle}</td>
                <td className="table__number mono">
                  {money(template.salaryMin)} – {money(template.salaryMax)}
                </td>
                <td className="table__number mono">{template.version}</td>
                <td className="table__number mono">{template.documentCount}</td>
              </tr>
            ))}
          </tbody>
        </Table>
      ) : null}
    </article>
  )
}
