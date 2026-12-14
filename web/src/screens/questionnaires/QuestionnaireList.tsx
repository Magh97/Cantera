import { useEffect, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiFailure } from '../../api/client'
import { listQuestionnaires, type QuestionnaireListItem } from '../../api/questionnaires'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { t } from '../../i18n/language'
import { CatalogsNav } from '../catalogs/CatalogsNav'

/**
 * UI.md section 8, `Questionnaire list`. The version, the question count and the condition count
 * are the three numbers a recruiter uses to know whether the questionnaire is the one they think.
 */
export function QuestionnaireList() {
  const [items, setItems] = useState<QuestionnaireListItem[]>([])
  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const navigate = useNavigate()

  useEffect(() => {
    let alive = true

    listQuestionnaires(currentToken())
      .then((rows) => {
        if (alive) {
          setItems(rows)
          setLoading(false)
        }
      })
      .catch((error) => {
        if (alive) {
          setFailure(error instanceof ApiFailure ? error : null)
          setLoading(false)
        }
      })

    return () => {
      alive = false
    }
  }, [])

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Cuestionarios', 'Questionnaires')}</h1>
          <p className="meta">
            {t(
              'El general y el de cada plantilla, con sus versiones. Editar uno en uso crea la versión siguiente y deja la anterior intacta.',
              'The general one and one per template, with their versions. Editing one in use creates the next version and leaves the previous one untouched.',
            )}
          </p>
        </div>
        <Button onClick={() => navigate('/catalogos/cuestionarios/nuevo')}>{t('Nuevo cuestionario', 'New questionnaire')}</Button>
      </header>

      <CatalogsNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? t('Sin conexión con el servidor.', 'No connection to the server.')
              : t('No se pudieron leer los cuestionarios.', 'The questionnaires could not be read.')
          }
        />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && items.length === 0 ? (
        <div className="empty">
          <p>{t('No hay cuestionarios. El general es el primero que conviene crear.', 'There are no questionnaires. The general one is the first worth creating.')}</p>
        </div>
      ) : null}

      {!loading && items.length > 0 ? (
        <Table>
          <caption className="visually-hidden">{t('Cuestionarios, versiones y preguntas', 'Questionnaires, versions and questions')}</caption>
          <thead>
            <tr>
              <th scope="col">{t('Nombre', 'Name')}</th>
              <th scope="col">{t('Alcance', 'Scope')}</th>
              <th scope="col">{t('Versión', 'Version')}</th>
              <th scope="col">{t('Preguntas', 'Questions')}</th>
              <th scope="col">{t('Condiciones', 'Conditions')}</th>
              <th scope="col">{t('Estado', 'Status')}</th>
            </tr>
          </thead>
          <tbody>
            {items.map((item) => (
              <tr key={item.id}>
                <td>
                  <Link className="link" to={`/catalogos/cuestionarios/${item.id}`}>
                    {item.name}
                  </Link>
                </td>
                <td>{item.scope === 'general' ? t('General', 'General') : t('Del puesto', 'For the job')}</td>
                <td className="mono">{item.version}</td>
                <td className="mono">{item.questionCount}</td>
                <td className="mono">{item.conditionCount}</td>
                <td>
                  {item.active ? (
                    <span className="chip chip--open">{t('Activa', 'Active')}</span>
                  ) : (
                    <span className="chip">{t('Histórica', 'Historical')}</span>
                  )}
                  {item.inUse ? <span className="meta"> · {t('en uso', 'in use')}</span> : null}
                </td>
              </tr>
            ))}
          </tbody>
        </Table>
      ) : null}
    </article>
  )
}
