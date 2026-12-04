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
          message: 'La oferta necesita su fecha de inicio.',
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
          message: 'Un salario fuera de banda necesita el motivo escrito del aprobador.',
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
          message: 'La respuesta necesita su evidencia: el correo, la nota o la llamada.',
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
          message: 'No se pudo descargar la carta de oferta.',
          correlationId: '',
        }),
      )
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{vacancy ? `Oferta — ${vacancy.vacancy.snapshot.positionTitle}` : 'Oferta'}</h1>
          <p className="meta">
            {applicationId ? `Postulación ${folio(applicationId)}. ` : ''}
            La banda de la vacante acompaña al salario; un valor fuera de ella necesita al aprobador.
          </p>
        </div>
        <div className="row-actions">
          {id ? (
            <Link className="link" to={`/vacantes/${id}/finalistas`}>
              Volver a finalistas
            </Link>
          ) : null}
          {id && applicationId ? (
            <Link className="link" to={`/vacantes/${id}/postulaciones/${applicationId}/contrato`}>
              Ir al contrato
            </Link>
          ) : null}
          {id ? (
            <Link className="link" to={`/vacantes/${id}/embudo`}>
              Ver el embudo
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
                  : 'No se pudo guardar la oferta.'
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
          <p>Solo un reclutador o un administrador gestiona ofertas.</p>
        </div>
      ) : null}

      {!loading && canCreate && vacancy && !offer ? (
        <section className="panel" aria-labelledby="offer-create">
          <h2 id="offer-create">Crear la oferta</h2>

          <p className="meta">
            Banda de la vacante: {money(vacancy.vacancy.snapshot.salaryMin)} a{' '}
            {money(vacancy.vacancy.snapshot.salaryMax)}.
            {midpoint !== null ? ` Punto medio: ${money(midpoint.toFixed(2))}.` : ''}
          </p>

          <div className="inline-fields">
            <div className="field">
              <label className="field__label" htmlFor="offer-salary">
                Salario mensual bruto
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
                  ? `${money(bandMin.toFixed(2))} a ${money(bandMax.toFixed(2))}`
                  : 'Sin banda'}
              </p>
            </div>

            <div className="field">
              <label className="field__label" htmlFor="offer-start">
                Fecha de inicio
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
                Tipo de contrato
              </label>
              <select
                id="offer-type"
                className="field__input"
                value={contractType}
                onChange={(event) => setContractType(event.target.value)}
              >
                <option value="permanent">Permanente</option>
                <option value="temporary">Temporal</option>
                <option value="internship">Prácticas</option>
                <option value="other">Otro</option>
              </select>
            </div>
          </div>

          <div className="field">
            <label className="field__label" htmlFor="offer-benefits">
              Beneficios (opcional)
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
                  Motivo del override
                </label>
                <textarea
                  id="offer-override"
                  className="field__input field__textarea"
                  rows={2}
                  value={overrideReason}
                  onChange={(event) => setOverrideReason(event.target.value)}
                />
                <p className="meta">
                  El salario está fuera de la banda. Se guarda con tu motivo y el override queda
                  auditado.
                </p>
              </div>
            ) : (
              <p className="notice__message">
                El salario está fuera de la banda. Solo un aprobador puede autorizarlo con un motivo
                escrito.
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
              Crear la oferta
            </Button>
          </div>
        </section>
      ) : null}

      {!loading && offer ? (
        <section className="panel" aria-labelledby="offer-detail">
          <h2 id="offer-detail">Oferta registrada</h2>

          <dl className="facts">
            <div className="facts__row">
              <dt>Salario mensual</dt>
              <dd className="mono">{money(offer.salaryMonthly)}</dd>
            </div>
            <div className="facts__row">
              <dt>Banda</dt>
              <dd className="mono">
                {money(offer.bandMin)} a {money(offer.bandMax)}
              </dd>
            </div>
            <div className="facts__row">
              <dt>Inicio</dt>
              <dd>{dateOnly(offer.startDate)}</dd>
            </div>
            <div className="facts__row">
              <dt>Tipo de contrato</dt>
              <dd>{contractTypeLabel(offer.contractType)}</dd>
            </div>
            <div className="facts__row">
              <dt>Beneficios</dt>
              <dd>{offer.benefits ?? 'No especificados'}</dd>
            </div>
            <div className="facts__row">
              <dt>Estado</dt>
              <dd>
                <span className="chip">{offerState(offer.status)}</span>
              </dd>
            </div>
            <div className="facts__row">
              <dt>Vencimiento</dt>
              <dd>{offer.expiresOn ? dateOnly(offer.expiresOn) : 'Sin extender'}</dd>
            </div>
            {offer.respondedAt ? (
              <div className="facts__row">
                <dt>Respondida</dt>
                <dd>{dateTime(offer.respondedAt)}</dd>
              </div>
            ) : null}
            {offer.responseEvidence ? (
              <div className="facts__row">
                <dt>Evidencia</dt>
                <dd>{offer.responseEvidence}</dd>
              </div>
            ) : null}
            {offer.bandOverrideReason ? (
              <div className="facts__row">
                <dt>Motivo del override</dt>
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
                Extender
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
                  Aceptar
                </Button>
                <Button
                  variant="quiet"
                  onClick={() => {
                    setResponding('declined')
                    setEvidence('')
                    setFailure(null)
                  }}
                >
                  Rechazar
                </Button>
              </>
            ) : null}
            {offer.status !== 'draft' ? (
              <Button variant="quiet" onClick={() => void letter()}>
                Carta PDF
              </Button>
            ) : null}
          </div>
        </section>
      ) : null}

      {!loading && offer && extending ? (
        <section className="panel" aria-labelledby="offer-extend">
          <h3 id="offer-extend">Extender la oferta</h3>

          <div className="field">
            <label className="field__label" htmlFor="offer-expires">
              Vencimiento (opcional)
            </label>
            <input
              id="offer-expires"
              className="field__input"
              type="date"
              value={expiresOn}
              onChange={(event) => setExpiresOn(event.target.value)}
            />
            <p className="meta">
              Si lo dejas vacío se usa el plazo en días hábiles configurado por la instalación.
            </p>
          </div>

          <div className="form__actions">
            <Button loading={busy} onClick={() => void submitExtend()}>
              Extender la oferta
            </Button>
            <Button
              variant="quiet"
              onClick={() => {
                setExtending(false)
                setExpiresOn('')
              }}
            >
              Cancelar
            </Button>
          </div>
        </section>
      ) : null}

      {!loading && offer && responding ? (
        <section className="panel" aria-labelledby="offer-response">
          <h3 id="offer-response">
            {responding === 'accepted' ? 'Aceptar la oferta' : 'Rechazar la oferta'}
          </h3>

          <div className="field">
            <label className="field__label" htmlFor="offer-evidence">
              Evidencia
            </label>
            <textarea
              id="offer-evidence"
              className="field__input field__textarea"
              rows={3}
              value={evidence}
              onChange={(event) => setEvidence(event.target.value)}
            />
            <p className="meta">El correo, la nota o la llamada que registra la respuesta.</p>
          </div>

          <div className="form__actions">
            <Button
              loading={busy}
              disabled={evidence.trim().length === 0}
              onClick={() => void submitResponse(responding)}
            >
              {responding === 'accepted' ? 'Registrar la aceptación' : 'Registrar el rechazo'}
            </Button>
            <Button
              variant="quiet"
              onClick={() => {
                setResponding(null)
                setEvidence('')
              }}
            >
              Cancelar
            </Button>
          </div>
        </section>
      ) : null}
    </article>
  )
}
