import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import {
  inAppInbox,
  markAllRead,
  markRead,
  notificationEvents,
  updateNotificationEvent,
  type InAppInbox,
  type NotificationEvent,
} from '../../api/notifications'
import { currentToken, signedInProfile } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { dateTime } from '../../i18n/labels'
import { t } from '../../i18n/language'

/**
 * V2-085 and V2-086. The centre of the signed-in account and, for RH, the event catalogue: each
 * event says whether it travels in the app, by mail or both, and a retired event stays silent.
 */
export function NotificationCenterScreen() {
  const profile = signedInProfile()
  const canManage =
    profile?.roles.some((role) => role === 'rh_manager' || role === 'administrator') ?? false
  const [inbox, setInbox] = useState<InAppInbox | null>(null)
  const [events, setEvents] = useState<NotificationEvent[]>([])
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<ApiFailure | null>(null)

  useEffect(() => {
    let alive = true

    Promise.all([
      inAppInbox(currentToken()),
      canManage ? notificationEvents(currentToken()) : Promise.resolve([]),
    ])
      .then(([loadedInbox, loadedEvents]) => {
        if (alive) {
          setInbox(loadedInbox)
          setEvents(loadedEvents)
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
  }, [canManage])

  async function reload() {
    setInbox(await inAppInbox(currentToken()))

    if (canManage) {
      setEvents(await notificationEvents(currentToken()))
    }
  }

  async function read(id: string) {
    setBusy(true)
    setFailure(null)

    try {
      await markRead(currentToken(), id)
      await reload()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  async function readAll() {
    setBusy(true)
    setFailure(null)

    try {
      await markAllRead(currentToken())
      await reload()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  async function toggle(event: NotificationEvent, field: 'inApp' | 'email' | 'active') {
    setFailure(null)

    try {
      await updateNotificationEvent(currentToken(), event.key, {
        inApp: field === 'inApp' ? !event.inApp : event.inApp,
        email: field === 'email' ? !event.email : event.email,
        active: field === 'active' ? !event.active : event.active,
      })
      await reload()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Notificaciones', 'Notifications')}</h1>
          <p className="meta">
            {t(
              'Lo que te toca en la aplicación. El catálogo decide qué eventos también salen por correo.',
              'What concerns you in the app. The catalogue decides which events also go out by email.',
            )}
          </p>
        </div>
        <div className="row-actions">
          <Button variant="quiet" loading={busy} onClick={() => void readAll()}>
            {t('Marcar todo como leído', 'Mark all as read')}
          </Button>
        </div>
      </header>

      {failure ? (
        <ErrorNotice failure={failure} message={t('No se pudo leer el centro de notificaciones.', 'Could not read the notification center.')} />
      ) : null}

      {loading ? (
        <div className="sheet-loading" aria-busy="true">
          <span className="skeleton skeleton--field" />
          <span className="skeleton skeleton--field" />
        </div>
      ) : null}

      {!loading && inbox ? (
        <section className="panel" aria-labelledby="inbox-title">
          <h2 id="inbox-title">
            {t('Bandeja', 'Inbox')} {inbox.unread > 0 ? <span className="tag">{inbox.unread} {t('sin leer', 'unread')}</span> : null}
          </h2>

          {inbox.items.length === 0 ? (
            <p className="meta">{t('No tienes notificaciones.', 'You have no notifications.')}</p>
          ) : (
            <ol className="portal__sections">
              {inbox.items.map((notice) => (
                <li className="portal__section" key={notice.id}>
                  <div>
                    <p>
                      {notice.link ? (
                        <Link className="link" to={notice.link}>
                          {notice.label}
                        </Link>
                      ) : (
                        notice.label
                      )}
                      <span className="meta"> · {notice.group}</span>
                    </p>
                    <p className="meta">{dateTime(notice.createdAt)}</p>
                  </div>
                  {notice.readAt ? (
                    <span className="tag">{t('Leída', 'Read')}</span>
                  ) : (
                    <button
                      type="button"
                      className="link"
                      disabled={busy}
                      onClick={() => void read(notice.id)}
                    >
                      {t('Marcar leída', 'Mark as read')}
                    </button>
                  )}
                </li>
              ))}
            </ol>
          )}
        </section>
      ) : null}

      {!loading && canManage ? (
        <section className="panel" aria-labelledby="events-title">
          <h2 id="events-title">{t('Catálogo de eventos', 'Event catalogue')}</h2>
          <Table>
            <caption className="visually-hidden">{t('Eventos y sus canales', 'Events and their channels')}</caption>
            <thead>
              <tr>
                <th scope="col">{t('Evento', 'Event')}</th>
                <th scope="col">{t('Grupo', 'Group')}</th>
                <th scope="col">{t('En la app', 'In the app')}</th>
                <th scope="col">{t('Correo', 'Email')}</th>
                <th scope="col">{t('Activo', 'Active')}</th>
              </tr>
            </thead>
            <tbody>
              {events.map((event) => (
                <tr key={event.key}>
                  <td>{event.label}</td>
                  <td className="meta">{event.group}</td>
                  <td>
                    <input
                      type="checkbox"
                      aria-label={t(`${event.label} en la app`, `${event.label} in the app`)}
                      checked={event.inApp}
                      onChange={() => void toggle(event, 'inApp')}
                    />
                  </td>
                  <td>
                    <input
                      type="checkbox"
                      aria-label={t(`${event.label} por correo`, `${event.label} by email`)}
                      checked={event.email}
                      onChange={() => void toggle(event, 'email')}
                    />
                  </td>
                  <td>
                    <input
                      type="checkbox"
                      aria-label={t(`${event.label} activo`, `${event.label} active`)}
                      checked={event.active}
                      onChange={() => void toggle(event, 'active')}
                    />
                  </td>
                </tr>
              ))}
            </tbody>
          </Table>
        </section>
      ) : null}
    </article>
  )
}
