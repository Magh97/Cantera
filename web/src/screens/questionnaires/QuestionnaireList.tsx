import { useEffect, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiFailure } from '../../api/client'
import { listQuestionnaires, type QuestionnaireListItem } from '../../api/questionnaires'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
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
          <h1>Cuestionarios</h1>
          <p className="meta">
            El general y el de cada plantilla, con sus versiones. Editar uno en uso crea la versión
            siguiente y deja la anterior intacta.
          </p>
        </div>
        <Button onClick={() => navigate('/catalogos/cuestionarios/nuevo')}>Nuevo cuestionario</Button>
      </header>

      <CatalogsNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? 'Sin conexión con el servidor.'
              : 'No se pudieron leer los cuestionarios.'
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
          <p>No hay cuestionarios. El general es el primero que conviene crear.</p>
        </div>
      ) : null}

      {!loading && items.length > 0 ? (
        <table className="table">
          <caption className="visually-hidden">Cuestionarios, versiones y preguntas</caption>
          <thead>
            <tr>
              <th scope="col">Nombre</th>
              <th scope="col">Alcance</th>
              <th scope="col">Versión</th>
              <th scope="col">Preguntas</th>
              <th scope="col">Condiciones</th>
              <th scope="col">Estado</th>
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
                <td>{item.scope === 'general' ? 'General' : 'Del puesto'}</td>
                <td className="mono">{item.version}</td>
                <td className="mono">{item.questionCount}</td>
                <td className="mono">{item.conditionCount}</td>
                <td>
                  {item.active ? (
                    <span className="chip chip--open">Activa</span>
                  ) : (
                    <span className="chip">Histórica</span>
                  )}
                  {item.inUse ? <span className="meta"> · en uso</span> : null}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : null}
    </article>
  )
}
