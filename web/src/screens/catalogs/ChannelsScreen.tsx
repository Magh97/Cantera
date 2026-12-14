import { useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import { createChannel, listChannels, setChannelActive, type Channel } from '../../api/publications'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { Table } from '../../components/Table'
import { t } from '../../i18n/language'
import { CatalogsNav } from './CatalogsNav'

/**
 * UI.md section 6: built-in channels are deactivatable, not deletable. A channel that was used to
 * publish something is part of the record of where the vacancy went, so the row stays.
 */
export function ChannelsScreen() {
  const [channels, setChannels] = useState<Channel[]>([])
  const [key, setKey] = useState('')
  const [name, setName] = useState('')
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [busy, setBusy] = useState(false)

  function load() {
    listChannels(currentToken())
      .then(setChannels)
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }

  useEffect(load, [])

  async function add(event: React.FormEvent) {
    event.preventDefault()
    setBusy(true)
    setFailure(null)

    try {
      await createChannel(currentToken(), key, name)
      setKey('')
      setName('')
      load()
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    } finally {
      setBusy(false)
    }
  }

  async function toggle(channel: Channel) {
    setFailure(null)

    try {
      const updated = await setChannelActive(currentToken(), channel.id, !channel.active)
      setChannels((current) => current.map((item) => (item.id === updated.id ? updated : item)))
    } catch (error) {
      setFailure(error instanceof ApiFailure ? error : null)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Canales', 'Channels')}</h1>
          <p className="meta">
            {t(
              'Dónde se publica una vacante. El sistema no publica por ti: registra el texto y dónde lo pegaste.',
              'Where a vacancy is published. The system does not publish for you: it records the text and where you pasted it.',
            )}
          </p>
        </div>
      </header>

      <CatalogsNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'NETWORK_UNREACHABLE'
              ? t('Sin conexión con el servidor.', 'No connection to the server.')
              : failure.message ||
                t('No se pudo completar la operación de canales.', 'The channels operation could not be completed.')
          }
        />
      ) : null}

      <Table>
        <caption className="visually-hidden">{t('Canales de publicación', 'Publication channels')}</caption>
        <thead>
          <tr>
            <th scope="col">{t('Clave', 'Key')}</th>
            <th scope="col">{t('Nombre', 'Name')}</th>
            <th scope="col">{t('Origen', 'Source')}</th>
            <th scope="col">{t('Estado', 'Status')}</th>
            <th scope="col">{t('Acciones', 'Actions')}</th>
          </tr>
        </thead>
        <tbody>
          {channels.map((channel) => (
            <tr key={channel.id}>
              <td className="mono">{channel.key}</td>
              <td>{channel.name}</td>
              <td>{channel.builtin ? t('Del sistema', 'Built-in') : t('Propio', 'Custom')}</td>
              <td>{channel.active ? t('Vigente', 'Active') : t('Retirado', 'Retired')}</td>
              <td className="table__number">
                <Button variant="quiet" onClick={() => void toggle(channel)}>
                  {channel.active ? t('Retirar', 'Retire') : t('Reactivar', 'Reactivate')}
                </Button>
              </td>
            </tr>
          ))}
        </tbody>
      </Table>

      <form className="form" onSubmit={add}>
        <h2>{t('Agregar un canal propio', 'Add a custom channel')}</h2>
        <div className="form__row">
          <Field label={t('Clave', 'Key')} type="text" value={key} onChange={setKey} autoComplete="off" />
          <Field label={t('Nombre', 'Name')} type="text" value={name} onChange={setName} autoComplete="off" />
        </div>
        <div className="form__actions">
          <Button type="submit" loading={busy}>
            {t('Agregar canal', 'Add channel')}
          </Button>
        </div>
      </form>
    </article>
  )
}
