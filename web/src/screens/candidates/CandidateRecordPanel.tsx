import { useCallback, useEffect, useState } from 'react'
import {
  candidateDocuments,
  candidatePhotoUrl,
  candidateRecord,
  reviewCandidateDocument,
  sendPortalAccess,
  uploadCandidateDocument,
  uploadCandidatePhoto,
  type PortalAccessLink,
} from '../../api/candidateRecord'
import { ApiFailure } from '../../api/client'
import type { PortalChecklist, PortalChecklistItem, PortalRecord } from '../../api/portal'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { dateOnly } from '../../i18n/labels'

/**
 * V2-024. The expediente tab: the profile the portal wrote, the photo, the checklist with its review
 * and the link RH resends. The CURP and the NSS arrive masked; the screen never asks the API for
 * the clear value.
 */
export function CandidateRecordPanel({ candidateId }: { candidateId: string }) {
  const [record, setRecord] = useState<PortalRecord | null>(null)
  const [checklist, setChecklist] = useState<PortalChecklist | null>(null)
  const [photoUrl, setPhotoUrl] = useState<string | null>(null)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [busy, setBusy] = useState<string | null>(null)
  const [rejecting, setRejecting] = useState<string | null>(null)
  const [reason, setReason] = useState('')
  const [access, setAccess] = useState<PortalAccessLink | null>(null)

  const refresh = useCallback(async () => {
    const token = currentToken()
    const [nextRecord, nextChecklist] = await Promise.all([
      candidateRecord(token, candidateId),
      candidateDocuments(token, candidateId),
    ])

    setRecord(nextRecord)
    setChecklist(nextChecklist)
    setPhotoUrl(await candidatePhotoUrl(token, candidateId))
  }, [candidateId])

  useEffect(() => {
    let alive = true

    refresh().catch((error) => alive && setFailure(error instanceof ApiFailure ? error : null))

    return () => {
      alive = false
    }
  }, [refresh])

  useEffect(() => () => {
    if (photoUrl) {
      URL.revokeObjectURL(photoUrl)
    }
  }, [photoUrl])

  async function review(item: PortalChecklistItem, decision: 'approve' | 'reject') {
    if (!item.documentId) {
      return
    }

    setBusy(item.documentId)
    setFailure(null)

    try {
      await reviewCandidateDocument(
        currentToken(),
        candidateId,
        item.documentId,
        decision,
        decision === 'reject' ? reason : undefined,
      )
      setRejecting(null)
      setReason('')
      await refresh()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(null)
    }
  }

  async function upload(item: PortalChecklistItem, file: File | null) {
    if (!file) {
      return
    }

    setBusy(item.documentTypeId)
    setFailure(null)

    try {
      await uploadCandidateDocument(currentToken(), candidateId, item.documentTypeId, file)
      await refresh()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(null)
    }
  }

  async function changePhoto(file: File | null) {
    if (!file) {
      return
    }

    setBusy('photo')
    setFailure(null)

    try {
      await uploadCandidatePhoto(currentToken(), candidateId, file)
      await refresh()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(null)
    }
  }

  async function resend() {
    setBusy('access')
    setFailure(null)

    try {
      setAccess(await sendPortalAccess(currentToken(), candidateId))
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(null)
    }
  }

  return (
    <>
      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'FILE_REJECTED'
              ? 'El archivo no es un PDF, DOCX u ODT válido, o pasa de 15 MB.'
              : 'No se pudo completar la operación del expediente.'
          }
        />
      ) : null}

      {record ? (
        <section className="panel" aria-labelledby="record-profile-title">
          <h2 id="record-profile-title">Datos personales</h2>
          <dl className="facts">
            <div className="facts__row">
              <dt className="meta">CURP</dt>
              <dd className="mono">{record.personal.curpMasked ?? 'Sin capturar'}</dd>
            </div>
            <div className="facts__row">
              <dt className="meta">NSS</dt>
              <dd className="mono">{record.personal.nssMasked ?? 'Sin capturar'}</dd>
            </div>
            <div className="facts__row">
              <dt className="meta">Fecha de nacimiento</dt>
              <dd>{record.personal.birthDate ? dateOnly(record.personal.birthDate) : 'Sin capturar'}</dd>
            </div>
            <div className="facts__row">
              <dt className="meta">Dirección</dt>
              <dd>
                {record.personal.street
                  ? `${record.personal.street} ${record.personal.exteriorNumber ?? ''}, ${record.personal.neighborhood ?? ''}, ${record.personal.city ?? ''}, ${record.personal.state ?? ''} ${record.personal.postalCode ?? ''}`
                  : 'Sin capturar'}
              </dd>
            </div>
            <div className="facts__row">
              <dt className="meta">Emergencia</dt>
              <dd>
                {record.personal.emergencyName
                  ? `${record.personal.emergencyName} (${record.personal.emergencyRelationship ?? '—'}) ${record.personal.emergencyPhone ?? ''}`
                  : 'Sin capturar'}
              </dd>
            </div>
          </dl>

          <p className="meta">
            {record.progress.percent}% completado. Siguiente paso: {record.nextStep}.
          </p>
        </section>
      ) : null}

      <section className="panel" aria-labelledby="record-photo-title">
        <h2 id="record-photo-title">Foto</h2>
        {photoUrl ? <img className="portal__photo" src={photoUrl} alt="Foto del candidato" /> : <p className="empty">Sin foto.</p>}
        <label className="field__label" htmlFor="record-photo">
          {record?.photo ? 'Reemplazar la foto' : 'Subir una foto'}
        </label>
        <input
          id="record-photo"
          className="field__input"
          type="file"
          accept="image/jpeg,image/png"
          disabled={busy === 'photo'}
          onChange={(event) => void changePhoto(event.target.files?.[0] ?? null)}
        />
      </section>

      <section className="panel" aria-labelledby="record-documents-title">
        <h2 id="record-documents-title">Documentos</h2>
        <p className="meta">
          {checklist?.complete
            ? 'Todos los obligatorios están aprobados.'
            : `${checklist?.approved ?? 0} de ${checklist?.required ?? 0} obligatorios aprobados.`}
        </p>

        {checklist && checklist.items.length > 0 ? (
          <table className="table">
            <thead>
              <tr>
                <th scope="col">Tipo</th>
                <th scope="col">Estado</th>
                <th scope="col">Archivo</th>
                <th scope="col">Acciones</th>
              </tr>
            </thead>
            <tbody>
              {checklist.items.map((item) => (
                <tr key={item.documentTypeId}>
                  <td>
                    {item.name}
                    {item.required ? <span className="tag"> Obligatorio</span> : null}
                  </td>
                  <td>
                    {status(item)}
                    {item.reason ? <span className="meta"> · {item.reason}</span> : null}
                  </td>
                  <td className="mono">{item.fileName ?? '—'}</td>
                  <td>
                    <div className="row-actions">
                      <label className="link" htmlFor={`upload-${item.documentTypeId}`}>
                        Subir
                      </label>
                      <input
                        id={`upload-${item.documentTypeId}`}
                        className="visually-hidden"
                        type="file"
                        accept="application/pdf,.docx,.odt"
                        disabled={busy === item.documentTypeId}
                        onChange={(event) => void upload(item, event.target.files?.[0] ?? null)}
                      />
                      {item.documentId ? (
                        <>
                          <button
                            type="button"
                            className="link"
                            disabled={busy === item.documentId}
                            onClick={() => void review(item, 'approve')}
                          >
                            Aprobar
                          </button>
                          <button
                            type="button"
                            className="link"
                            disabled={busy === item.documentId}
                            onClick={() => setRejecting(item.documentId)}
                          >
                            Rechazar
                          </button>
                        </>
                      ) : null}
                    </div>
                    {rejecting === item.documentId ? (
                      <div className="portal__form">
                        <label className="field__label" htmlFor={`reason-${item.documentId}`}>
                          Motivo del rechazo
                        </label>
                        <input
                          id={`reason-${item.documentId}`}
                          className="field__input"
                          value={reason}
                          onChange={(event) => setReason(event.target.value)}
                        />
                        <div className="row-actions">
                          <Button onClick={() => void review(item, 'reject')}>Confirmar rechazo</Button>
                          <Button
                            variant="quiet"
                            onClick={() => {
                              setRejecting(null)
                              setReason('')
                            }}
                          >
                            Cancelar
                          </Button>
                        </div>
                      </div>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        ) : (
          <p className="empty">El expediente no pide documentos todavía.</p>
        )}
      </section>

      <section className="panel" aria-labelledby="record-access-title">
        <h2 id="record-access-title">Acceso al portal</h2>
        <p className="meta">Reenvía el enlace si el candidato lo perdió. La CURP no viaja en el correo.</p>
        <div className="row-actions">
          <Button loading={busy === 'access'} onClick={() => void resend()}>
            Reenviar acceso
          </Button>
        </div>
        {access ? (
          <div className="portal__form">
            <p className="meta">
              {access.emailSent ? `Enviado a ${access.recipient}.` : 'Sin SMTP: comparte este enlace.'}
            </p>
            <code className="login__secret">{access.link}</code>
          </div>
        ) : null}
      </section>
    </>
  )
}

function status(item: PortalChecklistItem): string {
  switch (item.status) {
    case 'approved':
      return 'Aprobado'
    case 'pending':
      return 'Pendiente de revisión'
    case 'rejected':
      return 'Rechazado'
    default:
      return 'Falta'
  }
}
