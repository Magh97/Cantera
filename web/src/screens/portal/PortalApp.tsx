import { useEffect, useState, type FormEvent } from 'react'
import { BrowserRouter, Navigate, Route, Routes, useNavigate, useSearchParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import { clearPortalSession, portalRecord, portalSignIn, portalToken, type PortalRecord } from '../../api/portal'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { unlockAt } from '../../i18n/labels'

/**
 * V2-022. The public portal lives outside the shell: its own routes, its own token and no internal
 * rail. The access sheet asks for the identifier in the link and the CURP; every failure answers
 * the same way, because a screen that says which half was wrong enumerates the other half.
 */
export function PortalApp() {
  return (
    <BrowserRouter>
      <Routes>
        <Route path="/portal" element={<PortalAccess />} />
        <Route path="/portal/expediente" element={<PortalHome />} />
        <Route path="*" element={<Navigate to="/portal" replace />} />
      </Routes>
    </BrowserRouter>
  )
}

function describe(failure: ApiFailure): string {
  switch (failure.code) {
    case 'UNAUTHORIZED':
      return 'El identificador de acceso o la CURP no coinciden.'
    case 'ACCOUNT_LOCKED':
      return failure.retryAfterSeconds
        ? `El acceso está bloqueado por demasiados intentos. Se abre a las ${unlockAt(failure.retryAfterSeconds)}.`
        : 'El acceso está bloqueado por demasiados intentos. Intenta de nuevo más tarde.'
    case 'RATE_LIMITED':
      return 'Demasiados intentos seguidos. Espera un minuto y vuelve a intentarlo.'
    case 'NETWORK_UNREACHABLE':
      return 'Sin conexión con el servidor. Revisa que el servicio esté encendido.'
    default:
      return 'No fue posible entrar al portal.'
  }
}

function PortalAccess() {
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const [accessId, setAccessId] = useState(() => params.get('acceso') ?? '')
  const [curp, setCurp] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    if (portalToken()) {
      navigate('/portal/expediente', { replace: true })
    }
  }, [navigate])

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setSubmitting(true)
    setFailure(null)

    try {
      await portalSignIn(accessId.trim(), curp.trim().toUpperCase())
      navigate('/portal/expediente', { replace: true })
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <main className="login">
      <section className="login__sheet" aria-labelledby="portal-access-title">
        <header className="login__header">
          <p className="mono login__folio">CANTERA · PORTAL</p>
          <h1 id="portal-access-title">Acceso al portal</h1>
          <p className="meta login__note">
            Usa el identificador que viene en tu enlace y tu CURP. La sesión dura doce horas.
          </p>
        </header>

        {failure ? <ErrorNotice failure={failure} message={describe(failure)} /> : null}

        <form className="login__form" onSubmit={submit} noValidate>
          <Field
            label="Identificador de acceso"
            type="text"
            value={accessId}
            onChange={setAccessId}
            autoComplete="off"
            disabled={submitting}
          />
          <Field
            label="CURP"
            type="text"
            value={curp}
            onChange={(value) => setCurp(value.toUpperCase())}
            autoComplete="off"
            disabled={submitting}
          />
          <Button type="submit" loading={submitting}>
            Entrar al portal
          </Button>
        </form>

        <p className="meta">
          Si el enlace venció, pide uno nuevo a Recursos Humanos. No compartas tu CURP con nadie.
        </p>
      </section>
    </main>
  )
}

function PortalHome() {
  const navigate = useNavigate()
  const [record, setRecord] = useState<PortalRecord | null>(null)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    if (!portalToken()) {
      navigate('/portal', { replace: true })
      return
    }

    let alive = true

    portalRecord()
      .then((loaded) => alive && setRecord(loaded))
      .catch((error) => {
        if (!alive) {
          return
        }

        if (error instanceof ApiFailure && error.code === 'UNAUTHORIZED') {
          clearPortalSession()
          navigate('/portal', { replace: true })
          return
        }

        setFailure(error instanceof ApiFailure ? error : null)
      })

    return () => {
      alive = false
    }
  }, [navigate])

  function leave() {
    clearPortalSession()
    navigate('/portal', { replace: true })
  }

  return (
    <main className="portal">
      <section className="portal__sheet" aria-labelledby="portal-record-title">
        <header className="portal__head">
          <div>
            <p className="mono login__folio">CANTERA · PORTAL</p>
            <h1 id="portal-record-title">{record ? `Hola, ${record.fullName}` : 'Tu expediente'}</h1>
            <p className="meta">
              {record
                ? `${record.email} · ${record.progress.completed} de ${record.progress.total} secciones`
                : 'Cargando tu expediente…'}
            </p>
          </div>
          <Button variant="quiet" onClick={leave}>
            Salir
          </Button>
        </header>

        {failure ? <ErrorNotice failure={failure} message={describe(failure)} /> : null}

        {record ? (
          <>
            <div className="portal__progress">
              <div
                className="portal__bar"
                role="progressbar"
                aria-valuenow={record.progress.percent}
                aria-valuemin={0}
                aria-valuemax={100}
                aria-label="Avance del expediente"
              >
                <span style={{ width: `${record.progress.percent}%` }} />
              </div>
              <p className="meta">
                {record.progress.percent}% completado. Siguiente paso: {record.nextStep}.
              </p>
            </div>

            <ul className="portal__sections">
              {record.progress.sections.map((section) => (
                <li className="portal__section" key={section.key}>
                  <div>
                    <p>{section.name}</p>
                    <p className="meta">
                      {section.detail ??
                        (section.status === 'complete' ? 'Completado' : 'Pendiente')}
                    </p>
                  </div>
                  <span className="tag">
                    {section.status === 'complete' ? 'Listo' : 'Pendiente'}
                  </span>
                </li>
              ))}
            </ul>

            <p className="meta">
              La captura de datos, foto y documentos se habilita en la siguiente entrega del portal.
            </p>
          </>
        ) : null}
      </section>
    </main>
  )
}
