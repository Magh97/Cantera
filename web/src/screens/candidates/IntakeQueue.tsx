import { useEffect, useRef, useState } from 'react'
import { useNavigate } from 'react-router'
import { ApiFailure } from '../../api/client'
import { createCandidate } from '../../api/candidates'
import { listIntakes, rejectIntake, routeIntake, uploadIntake, type IntakeQueueItem } from '../../api/intakes'
import { currentToken } from '../../api/session'
import { getVacancy, listVacancies, type VacancyDetail, type VacancyListItem } from '../../api/vacancies'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateTime, fileSize, intakeState } from '../../i18n/labels'
import { CandidatesNav } from './CandidatesNav'

/**
 * UI.md section 7, `Intake queue`. The oldest unrouted CV first, with the sender, the subject, the
 * file and the duplicate badge; routing asks for the vacancy and the channel its application will
 * inherit, and rejecting asks for a reason. A receipt that became a candidate has left the queue,
 * which is why the list is re-read after every action instead of patched in place.
 */
export function IntakeQueue() {
  const navigate = useNavigate()
  const [items, setItems] = useState<IntakeQueueItem[]>([])
  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [reload, setReload] = useState(0)
  const [routing, setRouting] = useState<IntakeQueueItem | null>(null)
  const [rejecting, setRejecting] = useState<IntakeQueueItem | null>(null)
  const [creating, setCreating] = useState<IntakeQueueItem | null>(null)
  const [uploading, setUploading] = useState(false)
  const [uploadFailure, setUploadFailure] = useState<ApiFailure | null>(null)
  const fileInput = useRef<HTMLInputElement>(null)

  useEffect(() => {
    let alive = true

    listIntakes(currentToken())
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
  }, [reload])

  function refresh() {
    setLoading(true)
    setFailure(null)
    setReload((count) => count + 1)
  }

  async function upload(file: File) {
    setUploading(true)
    setUploadFailure(null)

    try {
      await uploadIntake(currentToken(), file)
      if (fileInput.current) {
        fileInput.current.value = ''
      }
      refresh()
    } catch (error) {
      if (error instanceof ApiFailure) {
        setUploadFailure(error)
      }
    } finally {
      setUploading(false)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>Cola de recepciones</h1>
          <p className="meta">
            Los CV que llegaron y todavía no son candidatos. Enrutar fija la vacante y el canal; rechazar
            deja el motivo escrito.
          </p>
        </div>
        <div className="upload">
          <label className="field__label" htmlFor="cv-file">
            Subir un CV
          </label>
          <input
            ref={fileInput}
            id="cv-file"
            className="field__input"
            type="file"
            accept=".pdf,.docx,.odt"
            disabled={uploading}
            onChange={(event) => {
              const file = event.target.files?.[0]
              if (file) {
                void upload(file)
              }
            }}
          />
        </div>
      </header>

      <CandidatesNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? 'Sin conexión con el servidor.'
              : 'No se pudo leer la cola de recepciones.'
          }
        />
      ) : null}

      {uploadFailure ? (
        <ErrorNotice
          failure={uploadFailure}
          message={
            uploadFailure.code === 'FILE_REJECTED'
              ? uploadFailure.message
              : 'No se pudo subir el archivo.'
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
          <p>El buzón está al día. Los CVs nuevos aparecerán aquí en menos de dos minutos.</p>
        </div>
      ) : null}

      {!loading && items.length > 0 ? (
        <table className="table">
          <caption className="visually-hidden">Recepciones sin candidato, más antigua primero</caption>
          <thead>
            <tr>
              <th scope="col">Remitente</th>
              <th scope="col">Asunto</th>
              <th scope="col">Recibido</th>
              <th scope="col">Archivo</th>
              <th scope="col">Estado</th>
              <th scope="col">Acciones</th>
            </tr>
          </thead>
          <tbody>
            {items.map((item) => (
              <tr key={item.id}>
                <td className="mono">{item.fromAddress}</td>
                <td>{item.subject ?? <span className="meta">Sin asunto</span>}</td>
                <td>{dateTime(item.receivedAt)}</td>
                <td>
                  {item.fileName}
                  <span className="meta"> · {fileSize(item.sizeBytes)}</span>
                </td>
                <td>
                  <span className={`chip chip--${item.status}`}>{intakeState(item.status)}</span>
                </td>
                <td>
                  {item.status === 'routed' ? (
                    <button type="button" className="link" onClick={() => setCreating(item)}>
                      Crear candidato
                    </button>
                  ) : item.status === 'unrouted' || item.status === 'duplicate' ? (
                    <div className="row-actions">
                      <button type="button" className="link" onClick={() => setRouting(item)}>
                        Enrutar
                      </button>
                      <button type="button" className="link" onClick={() => setRejecting(item)}>
                        Rechazar
                      </button>
                    </div>
                  ) : (
                    <span className="meta">—</span>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : null}

      {routing ? (
        <RouteDialog
          item={routing}
          onClose={() => setRouting(null)}
          onRouted={() => {
            setRouting(null)
            refresh()
          }}
        />
      ) : null}

      {rejecting ? (
        <RejectDialog
          item={rejecting}
          onClose={() => setRejecting(null)}
          onRejected={() => {
            setRejecting(null)
            refresh()
          }}
        />
      ) : null}

      {creating ? (
        <CreateCandidateDialog
          item={creating}
          onClose={() => setCreating(null)}
          onCreated={(candidateId) => navigate(`/candidatos/${candidateId}`)}
        />
      ) : null}

      {uploading ? (
        <p className="meta" aria-live="polite">
          Subiendo el CV…
        </p>
      ) : null}
    </article>
  )
}

/**
 * CVS-04. The vacancy and the channel are chosen together because the application inherits both.
 * A vacancy with no channels says so instead of offering a route the API will refuse.
 */
function RouteDialog({
  item,
  onClose,
  onRouted,
}: {
  item: IntakeQueueItem
  onClose: () => void
  onRouted: () => void
}) {
  const [vacancies, setVacancies] = useState<VacancyListItem[]>([])
  const [vacancyId, setVacancyId] = useState('')
  const [detail, setDetail] = useState<VacancyDetail | null>(null)
  const [channelId, setChannelId] = useState('')
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    let alive = true

    listVacancies(currentToken(), 'open')
      .then((rows) => {
        if (alive) {
          setVacancies(rows)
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

  useEffect(() => {
    if (!vacancyId) {
      return
    }

    let alive = true

    getVacancy(currentToken(), vacancyId)
      .then((loaded) => {
        if (alive) {
          setDetail(loaded)
          setChannelId(loaded.channels[0]?.channelId ?? '')
        }
      })
      .catch((error) => {
        if (alive) {
          setFailure(error instanceof ApiFailure ? error : null)
        }
      })

    return () => {
      alive = false
    }
  }, [vacancyId])

  async function submit() {
    if (!vacancyId || !channelId) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      await routeIntake(currentToken(), item.id, { vacancyId, channelId })
      onRouted()
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="panel" role="dialog" aria-labelledby="route-titulo">
      <h2 id="route-titulo">Enrutar el CV de {item.fromAddress}</h2>
      <p className="meta">
        {item.fileName} · {fileSize(item.sizeBytes)}. La postulación nacerá con el canal que elijas.
      </p>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'VACANCY_STATE_INVALID'
              ? 'La vacante ya no está abierta; elige otra.'
              : failure.code === 'VALIDATION_FAILED'
                ? 'El canal no pertenece a la vacante.'
                : 'No se pudo enrutar la recepción.'
          }
        />
      ) : null}

      {loading ? (
        <p className="meta" aria-busy="true">
          Leyendo las vacantes abiertas…
        </p>
      ) : null}

      {!loading && vacancies.length === 0 ? (
        <p className="meta">
          No hay vacantes abiertas. Una se crea desde una solicitud aprobada, en el detalle de la solicitud.
        </p>
      ) : null}

      {!loading && vacancies.length > 0 ? (
        <div className="field">
          <label className="field__label" htmlFor="route-vacancy">
            Vacante
          </label>
          <select
            id="route-vacancy"
            className="field__input"
            value={vacancyId}
            onChange={(event) => {
              setVacancyId(event.target.value)
              setDetail(null)
              setChannelId('')
            }}
          >
            <option value="">Elige una vacante</option>
            {vacancies.map((vacancy) => (
              <option key={vacancy.id} value={vacancy.id}>
                {vacancy.positionTitle} · {vacancy.unitName}
              </option>
            ))}
          </select>
        </div>
      ) : null}

      {detail ? (
        detail.channels.length === 0 ? (
          <p className="meta">
            Esta vacante no tiene canales seleccionados. Agrega uno en su detalle antes de enrutar.
          </p>
        ) : (
          <div className="field">
            <label className="field__label" htmlFor="route-channel">
              Canal de origen
            </label>
            <select
              id="route-channel"
              className="field__input"
              value={channelId}
              onChange={(event) => setChannelId(event.target.value)}
            >
              {detail.channels.map((channel) => (
                <option key={channel.channelId} value={channel.channelId}>
                  {channel.channelName}
                </option>
              ))}
            </select>
          </div>
        )
      ) : null}

      <div className="form__actions">
        <Button loading={busy} disabled={!vacancyId || !channelId} onClick={() => void submit()}>
          Enrutar
        </Button>
        <Button variant="quiet" onClick={onClose}>
          Cancelar
        </Button>
      </div>
    </section>
  )
}

/** CVS-04. A receipt removed without a reason is a CV nobody can explain later. */
function RejectDialog({
  item,
  onClose,
  onRejected,
}: {
  item: IntakeQueueItem
  onClose: () => void
  onRejected: () => void
}) {
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  async function submit() {
    if (reason.trim().length === 0) {
      setFailure(
        new ApiFailure({
          code: 'REJECTION_REASON_REQUIRED',
          message: 'El rechazo necesita un motivo.',
          field: 'reason',
          correlationId: '',
        }),
      )
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      await rejectIntake(currentToken(), item.id, reason.trim())
      onRejected()
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="panel" role="dialog" aria-labelledby="reject-titulo">
      <h2 id="reject-titulo">Rechazar la recepción de {item.fromAddress}</h2>
      <p className="meta">{item.fileName} no se convertirá en candidato.</p>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'REJECTION_REASON_REQUIRED'
              ? 'El rechazo necesita un motivo.'
              : 'No se pudo rechazar la recepción.'
          }
        />
      ) : null}

      <div className="field">
        <label className="field__label" htmlFor="reject-reason">
          Motivo
        </label>
        <textarea
          id="reject-reason"
          className="field__input field__textarea"
          rows={3}
          value={reason}
          onChange={(event) => setReason(event.target.value)}
        />
      </div>

      <div className="form__actions">
        <Button loading={busy} onClick={() => void submit()}>
          Rechazar
        </Button>
        <Button variant="quiet" onClick={onClose}>
          Cancelar
        </Button>
      </div>
    </section>
  )
}

/**
 * T-061 and CAN-01. The receipt already knows the sender and the file, so the dialog does not ask
 * for them again: it asks for the name a mailbox line cannot give, and for the notice acceptance
 * that makes a candidate legal to keep.
 */
function CreateCandidateDialog({
  item,
  onClose,
  onCreated,
}: {
  item: IntakeQueueItem
  onClose: () => void
  onCreated: (candidateId: string) => void
}) {
  const [fullName, setFullName] = useState('')
  const [phone, setPhone] = useState('')
  const [noticeVersion, setNoticeVersion] = useState('2026-01')
  const [accepted, setAccepted] = useState(false)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  const ready = fullName.trim().length > 0 && noticeVersion.trim().length > 0 && accepted

  async function submit() {
    if (!ready) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      const created = await createCandidate(currentToken(), {
        intakeId: item.id,
        fullName: fullName.trim(),
        email: item.fromAddress,
        phone: phone.trim() || null,
        noticeVersion: noticeVersion.trim(),
        consentAccepted: accepted,
      })
      onCreated(created.id)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="panel" role="dialog" aria-labelledby="create-titulo">
      <h2 id="create-titulo">Crear el candidato de {item.fromAddress}</h2>
      <p className="meta">
        Vacante: {item.vacancyTitle ?? 'la vacante enrutada'} · archivo: {item.fileName}. La postulación
        nacerá en Recepción con el canal de la ruta.
      </p>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'CONSENT_REQUIRED'
              ? 'Registra el aviso de privacidad aceptado antes de crear el candidato.'
              : failure.code === 'EMAIL_ALREADY_EXISTS'
                ? 'Ya existe un candidato con ese correo. Fusiónalos en lugar de crear otro.'
                : failure.code === 'VALIDATION_FAILED'
                  ? 'Revisa el nombre y el correo del candidato.'
                  : 'No se pudo crear el candidato.'
          }
        />
      ) : null}

      <div className="field">
        <label className="field__label" htmlFor="create-name">
          Nombre completo
        </label>
        <input
          id="create-name"
          className="field__input"
          type="text"
          value={fullName}
          onChange={(event) => setFullName(event.target.value)}
          autoFocus
        />
      </div>

      <div className="field">
        <label className="field__label" htmlFor="create-email">
          Correo del remitente
        </label>
        <input id="create-email" className="field__input" type="email" value={item.fromAddress} readOnly />
        <p className="meta">Viene de la recepción; no se vuelve a pedir.</p>
      </div>

      <div className="field">
        <label className="field__label" htmlFor="create-phone">
          Teléfono <span className="meta">(opcional)</span>
        </label>
        <input
          id="create-phone"
          className="field__input"
          type="tel"
          value={phone}
          onChange={(event) => setPhone(event.target.value)}
        />
      </div>

      <div className="field">
        <label className="field__label" htmlFor="create-notice">
          Versión del aviso de privacidad
        </label>
        <input
          id="create-notice"
          className="field__input"
          type="text"
          value={noticeVersion}
          onChange={(event) => setNoticeVersion(event.target.value)}
        />
      </div>

      <label className="choice__option">
        <input type="checkbox" checked={accepted} onChange={(event) => setAccepted(event.target.checked)} />
        <span>La persona aceptó el aviso de privacidad en esta versión.</span>
      </label>

      <div className="form__actions">
        <Button loading={busy} disabled={!ready} onClick={() => void submit()}>
          Crear candidato
        </Button>
        <Button variant="quiet" onClick={onClose}>
          Cancelar
        </Button>
      </div>
    </section>
  )
}