import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import {
  createOffer,
  downloadOfferLetter,
  extendOffer,
  readOffer,
  respondOffer,
  type OfferView,
} from '../../api/offers'
import { currentToken, signedInProfile } from '../../api/session'
import { getVacancy, type VacancyDetail } from '../../api/vacancies'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { t } from '../../i18n/language'
import { contractTypeLabel, dateOnly, dateTime, folio, money, offerState } from '../../i18n/labels'

/**
 * T-096, OFF-01 to OFF-04. The offer screen is application-scoped: it reopens on the offer that
 * already exists, shows the band next to the salary, and lets an approver override an amount
 * outside it with a written reason. Extending and responding update the same view in place, so the
 * expiry and the answer are read without a second request.
 */
export function OfferScreen() {
  const { id, applicationId } = useParams()
  const profile = signedInProfile()
  const canCreate = profile?.roles.some((role) => role === 'recruiter' || role === 'administrator') ?? false
  const canOverride = profile?.roles.includes('approver') ?? false

  const [vacancy, setVacancy] = useState<VacancyDetail | null>(null)
  const [offer, setOffer] = useState<OfferView | null>(null)
  const [loading, setLoading] = useState(Boolean(id && applicationId))
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  const [salary, setSalary] = useState('')
  const [startDate, setStartDate] = useState('')
  const [contractType, setContractType] = useState('permanent')
  const [benefits, setBenefits] = useState('')
  const [overrideReason, setOverrideReason] = useState('')

  const [extending, setExtending] = useState(false)
  const [expiresOn, setExpiresOn] = useState('')

  const [responding, setResponding] = useState<'accepted' | 'declined' | null>(null)
  const [evidence, setEvidence] = useState('')

  useEffect(() => {
    let alive = true

    if (!id || !applicationId) {
      return
    }

    Promise.all([
      getVacancy(currentToken(), id),
      readOffer(currentToken(), applicationId).catch((error: unknown) => {
        // 404 is a state, not a failure: the application simply has no offer yet.
        if (error instanceof ApiFailure && error.code === 'NOT_FOUND') {
          return null
        }
        throw error
      }),
    ])
      .then(([loadedVacancy, loadedOffer]) => {
        if (!alive) {
          return
        }

        setVacancy(loadedVacancy)
        setOffer(loadedOffer)

        if (!loadedOffer) {
          const min = Number.parseFloat(loadedVacancy.vacancy.snapshot.salaryMin)
          const max = Number.parseFloat(loadedVacancy.vacancy.snapshot.salaryMax)
          if (Number.isFinite(min) && Number.isFinite(max)) {
            setSalary(((min + max) / 2).toFixed(2))
          }
        }

        setLoading(false)
      })
      .catch((error) => {
        if (!alive) {
          return
        }
        setFailure(error instanceof ApiFailure ? error : null)
        setLoading(false)
      })

    return () => {
      alive = false
    }
  }, [id, applicationId])

  const bandMin = vacancy ? Number.parseFloat(vacancy.vacancy.snapshot.salaryMin) : Number.NaN
  const bandMax = vacancy ? Number.parseFloat(vacancy.vacancy.snapshot.salaryMax) : Number.NaN
  const midpoint =
    Number.isFinite(bandMin) && Number.isFinite(bandMax) ? (bandMin + bandMax) / 2 : null
  const salaryValue = Number.parseFloat(salary)
  const outOfBand =
    Number.isFinite(salaryValue) &&
    Number.isFinite(bandMin) &&
    Number.isFinite(bandMax) &&
    (salaryValue < bandMin || salaryValue > bandMax)

  async function submitOffer() {
    if (!applicationId) {
      return
    }

    if (startDate.length === 0) {
      setFailure(
        new ApiFailure({
          code: 'VALIDATION_FAILED',
          message: t('La oferta necesita su fecha de inicio.', 'The offer needs its start date.'),
          field: 'startDate',
          correlationId: '',
        }),
      )
      return
    }

    if (outOfBand && canOverride && overrideReason.trim().length === 0) {
      setFailure(
        new ApiFailure({
          code: 'OFFER_OUT_OF_BAND',
          message: t(
            'Un salario fuera de banda necesita el motivo escrito del aprobador.',
            "A salary outside the band needs the approver's written reason.",
          ),
          field: 'overrideReason',
          correlationId: '',
        }),
      )
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      const created = await createOffer(currentToken(), applicationId, {
        salaryMonthly: salary.trim() || undefined,
        startDate,
        contractType,
        benefits: benefits.trim() || null,
        overrideReason: outOfBand && canOverride ? overrideReason.trim() : null,
      })
      setOffer(created)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function submitExtend() {
    if (!offer) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      const updated = await extendOffer(
        currentToken(),
        offer.id,
        expiresOn.trim() ? expiresOn.trim() : null,
      )
      setOffer(updated)
      setExtending(false)
      setExpiresOn('')
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function submitResponse(response: 'accepted' | 'declined') {
    if (!offer) {
      return
    }

    if (evidence.trim().length === 0) {
      setFailure(
        new ApiFailure({
          code: 'VALIDATION_FAILED',
          message: t(
            'La respuesta necesita su evidencia: el correo, la nota o la llamada.',
            'The response needs its evidence: the email, the note or the call.',
          ),
          field: 'evidence',
          correlationId: '',
        }),
      )
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      const updated = await respondOffer(currentToken(), offer.id, response, evidence.trim())
      setOffer(updated)
      setResponding(null)
      setEvidence('')
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  async function letter() {
    if (!offer) {
      return
    }

    try {
      await downloadOfferLetter(currentToken(), offer.id)
    } catch {
      setFailure(
        new ApiFailure({
          code: 'NETWORK_UNREACHABLE',
          message: t(
            'No se pudo descargar la carta de oferta.',
            'The offer letter could not be downloaded.',
          ),
          correlationId: '',
        }),
      )
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>
            {vacancy
              ? t(
                  `Oferta — ${vacancy.vacancy.snapshot.positionTitle}`,
                  `Offer — ${vacancy.vacancy.snapshot.positionTitle}`,
                )
              : t('Oferta', 'Offer')}
          </h1>
          <p className="meta">
            {offer?.candidateName
              ? `${offer.candidateName}. `
              : applicationId
                ? t(`Prospecto ${folio(applicationId)}. `, `Prospect ${folio(applicationId)}. `)
                : ''}
            {t(
              'La banda de la vacante acompaña al salario; un valor fuera de ella necesita al aprobador.',
              'The vacancy band accompanies the salary; a value outside it needs the approver.',
            )}
          </p>
        </div>
        <div className="row-actions">
          {id ? (
            <Link className="link" to={`/vacantes/${id}/finalistas`}>
              {t('Volver a finalistas', 'Back to finalists')}
            </Link>
          ) : null}
          {id && applicationId ? (
            <Link className="link" to={`/vacantes/${id}/postulaciones/${applicationId}/contrato`}>
              {t('Ir al contrato', 'Go to the contract')}
            </Link>
          ) : null}
          {id ? (
            <Link className="link" to={`/vacantes/${id}/embudo`}>
              {t('Ver el embudo', 'View the pipeline')}
            </Link>
          ) : null}
        </div>
      </header>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'OFFER_OUT_OF_BAND'
              ? failure.message
              : failure.code === 'OFFER_EXPIRED'
                ? failure.message
                : failure.code === 'VALIDATION_FAILED'
                  ? failure.message
                  : t('No se pudo guardar la oferta.', 'The offer could not be saved.')
          }
        />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && !canCreate ? (
        <div className="empty">
          <p>
            {t(
              'Solo un reclutador o un administrador gestiona ofertas.',
              'Only a recruiter or an administrator manages offers.',
            )}
          </p>
        </div>
      ) : null}

      {!loading && canCreate && vacancy && !offer ? (
        <section className="panel" aria-labelledby="offer-create">
          <h2 id="offer-create">{t('Crear la oferta', 'Create the offer')}</h2>

          <p className="meta">
            {t('Banda de la vacante:', 'Vacancy band:')} {money(vacancy.vacancy.snapshot.salaryMin)}{' '}
            {t('a', 'to')} {money(vacancy.vacancy.snapshot.salaryMax)}.
            {midpoint !== null
              ? t(
                  ` Punto medio: ${money(midpoint.toFixed(2))}.`,
                  ` Midpoint: ${money(midpoint.toFixed(2))}.`,
                )
              : ''}
          </p>

          <div className="inline-fields">
            <div className="field">
              <label className="field__label" htmlFor="offer-salary">
                {t('Salario mensual bruto', 'Gross monthly salary')}
              </label>
              <input
                id="offer-salary"
                className="field__input"
                type="number"
                min={0}
                step="0.01"
                value={salary}
                onChange={(event) => setSalary(event.target.value)}
              />
              <p className="meta">
                {Number.isFinite(bandMin) && Number.isFinite(bandMax)
                  ? t(
                      `${money(bandMin.toFixed(2))} a ${money(bandMax.toFixed(2))}`,
                      `${money(bandMin.toFixed(2))} to ${money(bandMax.toFixed(2))}`,
                    )
                  : t('Sin banda', 'No band')}
              </p>
            </div>

            <div className="field">
              <label className="field__label" htmlFor="offer-start">
                {t('Fecha de inicio', 'Start date')}
              </label>
              <input
                id="offer-start"
                className="field__input"
                type="date"
                value={startDate}
                onChange={(event) => setStartDate(event.target.value)}
              />
            </div>

            <div className="field">
              <label className="field__label" htmlFor="offer-type">
                {t('Tipo de contrato', 'Contract type')}
              </label>
              <select
                id="offer-type"
                className="field__input"
                value={contractType}
                onChange={(event) => setContractType(event.target.value)}
              >
                <option value="permanent">{t('Permanente', 'Permanent')}</option>
                <option value="temporary">{t('Temporal', 'Temporary')}</option>
                <option value="internship">{t('Prácticas', 'Internship')}</option>
                <option value="other">{t('Otro', 'Other')}</option>
              </select>
            </div>
          </div>

          <div className="field">
            <label className="field__label" htmlFor="offer-benefits">
              {t('Beneficios (opcional)', 'Benefits (optional)')}
            </label>
            <textarea
              id="offer-benefits"
              className="field__input field__textarea"
              rows={2}
              value={benefits}
              onChange={(event) => setBenefits(event.target.value)}
            />
          </div>

          {outOfBand ? (
            canOverride ? (
              <div className="field">
                <label className="field__label" htmlFor="offer-override">
                  {t('Motivo del override', 'Override reason')}
                </label>
                <textarea
                  id="offer-override"
                  className="field__input field__textarea"
                  rows={2}
                  value={overrideReason}
                  onChange={(event) => setOverrideReason(event.target.value)}
                />
                <p className="meta">
                  {t(
                    'El salario está fuera de la banda. Se guarda con tu motivo y el override queda auditado.',
                    'The salary is outside the band. It is saved with your reason and the override is audited.',
                  )}
                </p>
              </div>
            ) : (
              <p className="notice__message">
                {t(
                  'El salario está fuera de la banda. Solo un aprobador puede autorizarlo con un motivo escrito.',
                  'The salary is outside the band. Only an approver can authorize it with a written reason.',
                )}
              </p>
            )
          ) : null}

          <div className="form__actions">
            <Button
              loading={busy}
              disabled={
                startDate.length === 0 ||
                (outOfBand && canOverride && overrideReason.trim().length === 0)
              }
              onClick={() => void submitOffer()}
            >
              {t('Crear la oferta', 'Create the offer')}
            </Button>
          </div>
        </section>
      ) : null}

      {!loading && offer ? (
        <section className="panel" aria-labelledby="offer-detail">
          <h2 id="offer-detail">{t('Oferta registrada', 'Registered offer')}</h2>

          <dl className="facts">
            <div className="facts__row">
              <dt>{t('Salario mensual', 'Monthly salary')}</dt>
              <dd className="mono">{money(offer.salaryMonthly)}</dd>
            </div>
            <div className="facts__row">
              <dt>{t('Banda', 'Band')}</dt>
              <dd className="mono">
                {money(offer.bandMin)} {t('a', 'to')} {money(offer.bandMax)}
              </dd>
            </div>
            <div className="facts__row">
              <dt>{t('Inicio', 'Start')}</dt>
              <dd>{dateOnly(offer.startDate)}</dd>
            </div>
            <div className="facts__row">
              <dt>{t('Tipo de contrato', 'Contract type')}</dt>
              <dd>{contractTypeLabel(offer.contractType)}</dd>
            </div>
            <div className="facts__row">
              <dt>{t('Beneficios', 'Benefits')}</dt>
              <dd>{offer.benefits ?? t('No especificados', 'Not specified')}</dd>
            </div>
            <div className="facts__row">
              <dt>{t('Estado', 'Status')}</dt>
              <dd>
                <span className="chip">{offerState(offer.status)}</span>
              </dd>
            </div>
            <div className="facts__row">
              <dt>{t('Vencimiento', 'Expiry')}</dt>
              <dd>
                {offer.expiresOn ? dateOnly(offer.expiresOn) : t('Sin extender', 'Not extended')}
              </dd>
            </div>
            {offer.respondedAt ? (
              <div className="facts__row">
                <dt>{t('Respondida', 'Answered')}</dt>
                <dd>{dateTime(offer.respondedAt)}</dd>
              </div>
            ) : null}
            {offer.responseEvidence ? (
              <div className="facts__row">
                <dt>{t('Evidencia', 'Evidence')}</dt>
                <dd>{offer.responseEvidence}</dd>
              </div>
            ) : null}
            {offer.bandOverrideReason ? (
              <div className="facts__row">
                <dt>{t('Motivo del override', 'Override reason')}</dt>
                <dd>{offer.bandOverrideReason}</dd>
              </div>
            ) : null}
          </dl>

          <div className="form__actions">
            {offer.status === 'draft' || offer.status === 'extended' ? (
              <Button
                variant="quiet"
                onClick={() => {
                  setExtending(true)
                  setFailure(null)
                }}
              >
                {t('Extender', 'Extend')}
              </Button>
            ) : null}
            {offer.status === 'extended' ? (
              <>
                <Button
                  onClick={() => {
                    setResponding('accepted')
                    setEvidence('')
                    setFailure(null)
                  }}
                >
                  {t('Aceptar', 'Accept')}
                </Button>
                <Button
                  variant="quiet"
                  onClick={() => {
                    setResponding('declined')
                    setEvidence('')
                    setFailure(null)
                  }}
                >
                  {t('Rechazar', 'Decline')}
                </Button>
              </>
            ) : null}
            {offer.status !== 'draft' ? (
              <Button variant="quiet" onClick={() => void letter()}>
                {t('Carta PDF', 'PDF letter')}
              </Button>
            ) : null}
          </div>
        </section>
      ) : null}

      {!loading && offer && extending ? (
        <section className="panel" aria-labelledby="offer-extend">
          <h3 id="offer-extend">{t('Extender la oferta', 'Extend the offer')}</h3>

          <div className="field">
            <label className="field__label" htmlFor="offer-expires">
              {t('Vencimiento (opcional)', 'Expiry (optional)')}
            </label>
            <input
              id="offer-expires"
              className="field__input"
              type="date"
              value={expiresOn}
              onChange={(event) => setExpiresOn(event.target.value)}
            />
            <p className="meta">
              {t(
                'Si lo dejas vacío se usa el plazo en días hábiles configurado por la instalación.',
                'If left empty, the business-day term configured for the installation is used.',
              )}
            </p>
          </div>

          <div className="form__actions">
            <Button loading={busy} onClick={() => void submitExtend()}>
              {t('Extender la oferta', 'Extend the offer')}
            </Button>
            <Button
              variant="quiet"
              onClick={() => {
                setExtending(false)
                setExpiresOn('')
              }}
            >
              {t('Cancelar', 'Cancel')}
            </Button>
          </div>
        </section>
      ) : null}

      {!loading && offer && responding ? (
        <section className="panel" aria-labelledby="offer-response">
          <h3 id="offer-response">
            {responding === 'accepted'
              ? t('Aceptar la oferta', 'Accept the offer')
              : t('Rechazar la oferta', 'Decline the offer')}
          </h3>

          <div className="field">
            <label className="field__label" htmlFor="offer-evidence">
              {t('Evidencia', 'Evidence')}
            </label>
            <textarea
              id="offer-evidence"
              className="field__input field__textarea"
              rows={3}
              value={evidence}
              onChange={(event) => setEvidence(event.target.value)}
            />
            <p className="meta">
              {t(
                'El correo, la nota o la llamada que registra la respuesta.',
                'The email, note or call that records the response.',
              )}
            </p>
          </div>

          <div className="form__actions">
            <Button
              loading={busy}
              disabled={evidence.trim().length === 0}
              onClick={() => void submitResponse(responding)}
            >
              {responding === 'accepted'
                ? t('Registrar la aceptación', 'Record the acceptance')
                : t('Registrar el rechazo', 'Record the decline')}
            </Button>
            <Button
              variant="quiet"
              onClick={() => {
                setResponding(null)
                setEvidence('')
              }}
            >
              {t('Cancelar', 'Cancel')}
            </Button>
          </div>
        </section>
      ) : null}
    </article>
  )
}
