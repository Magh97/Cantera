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
import { Table } from '../../components/Table'
import { t } from '../../i18n/language'

const kindLabels: Record<string, string> = {
  yes_no: t('Sí / No', 'Yes / No'),
  single_choice: t('Opción única', 'Single choice'),
  multi_choice: t('Opción múltiple', 'Multiple choice'),
  number: t('Número', 'Number'),
  date: t('Fecha', 'Date'),
  text: t('Texto', 'Text'),
}

const operatorLabels: Record<string, string> = {
  equals: t('es igual a', 'equals'),
  not_equals: t('es distinto de', 'is not equal to'),
  in: t('está en', 'is in'),
  is_true: t('es verdadero', 'is true'),
  is_false: t('es falso', 'is false'),
  greater_than: t('es mayor que', 'is greater than'),
  less_than: t('es menor que', 'is less than'),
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
          <h1>{t('Cuestionario de la vacante', 'Vacancy questionnaire')}</h1>
          <p className="meta">
            {t(
              'Lo que se pregunta al postular. La versión adjunta no cambia aunque el cuestionario se edite después.',
              'What is asked when applying. The attached version does not change even if the questionnaire is edited later.',
            )}
          </p>
        </div>
        <div className="row-actions">
          {id ? (
            <Link className="link" to={`/vacantes/${id}/embudo`}>
              {t('Ver el embudo', 'View the pipeline')}
            </Link>
          ) : null}
          {id ? (
            <Link className="link" to={`/vacantes/${id}`}>
              {t('Ver la vacante', 'View the vacancy')}
            </Link>
          ) : null}
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? t('Sin conexión con el servidor.', 'No connection to the server.')
              : t('No se pudo leer el cuestionario de la vacante.', 'The vacancy questionnaire could not be read.')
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
            <h2>{t('Versiones adjuntas', 'Attached versions')}</h2>
            <dl className="facts">
              <div className="facts__row">
                <dt className="meta">{t('General', 'General')}</dt>
                <dd>
                  {questionnaires.general ? (
                    <>
                      <Link className="link" to={`/catalogos/cuestionarios/${questionnaires.general.questionnaireId}`}>
                        {questionnaires.general.name}
                      </Link>
                      <span className="meta">
                        {' '}
                        · v{questionnaires.general.version}
                        {questionnaires.general.inherited ? t(' · heredado', ' · inherited') : ''}
                      </span>
                    </>
                  ) : (
                    t('Sin cuestionario general', 'No general questionnaire')
                  )}
                </dd>
              </div>
              <div className="facts__row">
                <dt className="meta">{t('Del puesto', 'Job')}</dt>
                <dd>
                  {questionnaires.job ? (
                    <>
                      <Link className="link" to={`/catalogos/cuestionarios/${questionnaires.job.questionnaireId}`}>
                        {questionnaires.job.name}
                      </Link>
                      <span className="meta">
                        {' '}
                        · v{questionnaires.job.version}
                        {questionnaires.job.inherited ? t(' · heredado de la plantilla', ' · inherited from the template') : ''}
                      </span>
                    </>
                  ) : (
                    t('Sin cuestionario del puesto', 'No job questionnaire')
                  )}
                </dd>
              </div>
            </dl>
          </section>

          {questionnaires.questions.length === 0 ? (
            <div className="empty">
              <p>{t('La vacante no tiene preguntas. Adjunta un cuestionario general o uno de su plantilla.', 'The vacancy has no questions. Attach a general questionnaire or one from its template.')}</p>
            </div>
          ) : (
            <Table>
              <caption className="visually-hidden">{t('Preguntas del cuestionario de la vacante', 'Vacancy questionnaire questions')}</caption>
              <thead>
                <tr>
                  <th scope="col">#</th>
                  <th scope="col">{t('Alcance', 'Scope')}</th>
                  <th scope="col">{t('Código', 'Code')}</th>
                  <th scope="col">{t('Pregunta', 'Question')}</th>
                  <th scope="col">{t('Tipo', 'Type')}</th>
                  <th scope="col">{t('Banderas', 'Flags')}</th>
                  <th scope="col">{t('Condición', 'Condition')}</th>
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
                      {question.required ? <span className="chip">{t('Obligatoria', 'Required')}</span> : null}
                      {question.knockout ? <span className="chip chip--paused">{t('Knockout', 'Knockout')}</span> : null}
                      {question.redFlag ? <span className="chip chip--paused">{t('Bandera roja', 'Red flag')}</span> : null}
                    </td>
                    <td>
                      {question.condition ? conditionWords(question) : <span className="meta">—</span>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </Table>
          )}
        </>
      ) : null}
    </article>
  )
}

function scopeLabel(scope: QuestionnaireScope): string {
  return scope === 'general' ? t('General', 'General') : t('Del puesto', 'Job')
}

function conditionWords(question: ResolvedQuestion): string {
  const condition = question.condition!

  if (!condition) {
    return '—'
  }

  const operator = operatorLabels[condition.operator] ?? condition.operator
  const value = condition.value ?? ''

  return t(
    `Se muestra si «${condition.dependsOnCode}» ${operator}${value ? ` ${value}` : ''}`,
    `Shown if “${condition.dependsOnCode}” ${operator}${value ? ` ${value}` : ''}`,
  )
}
