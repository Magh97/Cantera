import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import {
  getVacancyQuestionnaires,
  type QuestionnaireScope,
  type ResolvedQuestion,
  type VacancyQuestionnaires,
} from '../../api/questionnaires'
import { currentToken } from '../../api/session'
import { ErrorNotice } from '../../components/ErrorNotice'

const kindLabels: Record<string, string> = {
  yes_no: 'Sí / No',
  single_choice: 'Opción única',
  multi_choice: 'Opción múltiple',
  number: 'Número',
  date: 'Fecha',
  text: 'Texto',
}

const operatorLabels: Record<string, string> = {
  equals: 'es igual a',
  not_equals: 'es distinto de',
  in: 'está en',
  is_true: 'es verdadero',
  is_false: 'es falso',
  greater_than: 'es mayor que',
  less_than: 'es menor que',
}

/**
 * UI.md section 9 and SCR-05. The vacancy's questionnaire is read as the merged list, with the
 * general questions first and the job ones after, each condition written in words. The version and
 * whether it is inherited are part of the answer, because a frozen version is a promise.
 */
export function VacancyQuestionnaireScreen() {
  const { id } = useParams()
  const [questionnaires, setQuestionnaires] = useState<VacancyQuestionnaires | null>(null)
  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    let alive = true

    if (!id) {
      return
    }

    getVacancyQuestionnaires(currentToken(), id)
      .then((loaded) => {
        if (alive) {
          setQuestionnaires(loaded)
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
  }, [id])

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Cuestionario de la vacante</h1>
          <p className="meta">
            Lo que se pregunta al postular. La versión adjunta no cambia aunque el cuestionario se
            edite después.
          </p>
        </div>
        <div className="row-actions">
          {id ? (
            <Link className="link" to={`/vacantes/${id}/embudo`}>
              Ver el embudo
            </Link>
          ) : null}
          {id ? (
            <Link className="link" to={`/vacantes/${id}`}>
              Ver la vacante
            </Link>
          ) : null}
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? 'Sin conexión con el servidor.'
              : 'No se pudo leer el cuestionario de la vacante.'
          }
        />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && questionnaires ? (
        <>
          <section className="panel">
            <h2>Versiones adjuntas</h2>
            <dl className="facts">
              <div className="facts__row">
                <dt className="meta">General</dt>
                <dd>
                  {questionnaires.general ? (
                    <>
                      <Link className="link" to={`/catalogos/cuestionarios/${questionnaires.general.questionnaireId}`}>
                        {questionnaires.general.name}
                      </Link>
                      <span className="meta">
                        {' '}
                        · v{questionnaires.general.version}
                        {questionnaires.general.inherited ? ' · heredado' : ''}
                      </span>
                    </>
                  ) : (
                    'Sin cuestionario general'
                  )}
                </dd>
              </div>
              <div className="facts__row">
                <dt className="meta">Del puesto</dt>
                <dd>
                  {questionnaires.job ? (
                    <>
                      <Link className="link" to={`/catalogos/cuestionarios/${questionnaires.job.questionnaireId}`}>
                        {questionnaires.job.name}
                      </Link>
                      <span className="meta">
                        {' '}
                        · v{questionnaires.job.version}
                        {questionnaires.job.inherited ? ' · heredado de la plantilla' : ''}
                      </span>
                    </>
                  ) : (
                    'Sin cuestionario del puesto'
                  )}
                </dd>
              </div>
            </dl>
          </section>

          {questionnaires.questions.length === 0 ? (
            <div className="empty">
              <p>La vacante no tiene preguntas. Adjunta un cuestionario general o uno de su plantilla.</p>
            </div>
          ) : (
            <table className="table">
              <caption className="visually-hidden">Preguntas del cuestionario de la vacante</caption>
              <thead>
                <tr>
                  <th scope="col">#</th>
                  <th scope="col">Alcance</th>
                  <th scope="col">Código</th>
                  <th scope="col">Pregunta</th>
                  <th scope="col">Tipo</th>
                  <th scope="col">Banderas</th>
                  <th scope="col">Condición</th>
                </tr>
              </thead>
              <tbody>
                {questionnaires.questions.map((question) => (
                  <tr key={question.id}>
                    <td className="mono">{question.orderNo}</td>
                    <td>{scopeLabel(question.scope)}</td>
                    <td className="mono">{question.code}</td>
                    <td>{question.prompt}</td>
                    <td>{kindLabels[question.kind] ?? question.kind}</td>
                    <td>
                      {question.required ? <span className="chip">Obligatoria</span> : null}
                      {question.knockout ? <span className="chip chip--paused">Knockout</span> : null}
                      {question.redFlag ? <span className="chip chip--paused">Bandera roja</span> : null}
                    </td>
                    <td>
                      {question.condition ? conditionWords(question) : <span className="meta">—</span>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </>
      ) : null}
    </article>
  )
}

function scopeLabel(scope: QuestionnaireScope): string {
  return scope === 'general' ? 'General' : 'Del puesto'
}

function conditionWords(question: ResolvedQuestion): string {
  const condition = question.condition!

  if (!condition) {
    return '—'
  }

  const operator = operatorLabels[condition.operator] ?? condition.operator
  const value = condition.value ?? ''

  return `Se muestra si «${condition.dependsOnCode}» ${operator}${value ? ` ${value}` : ''}`
}
