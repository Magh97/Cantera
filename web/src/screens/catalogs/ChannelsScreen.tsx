import { useEffect, useState } from 'react'
import { ApiFailure } from '../../api/client'
import { createChannel, listChannels, setChannelActive, type Channel } from '../../api/publications'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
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
          <h1>Canales</h1>
          <p className="meta">
            Dónde se publica una vacante. El sistema no publica por ti: registra el texto y dónde lo
            pegaste.
          </p>
        </div>
      </header>

      <CatalogsNav />

      {failure ? <ErrorNotice failure={failure} message="No se pudo completar la operación de canales." /> : null}

      <table className="table">
        <caption className="visually-hidden">Canales de publicación</caption>
        <thead>
          <tr>
            <th scope="col">Clave</th>
            <th scope="col">Nombre</th>
            <th scope="col">Origen</th>
            <th scope="col">Estado</th>
            <th scope="col" />
          </tr>
        </thead>
        <tbody>
          {channels.map((channel) => (
            <tr key={channel.id}>
              <td className="mono">{channel.key}</td>
              <td>{channel.name}</td>
              <td>{channel.builtin ? 'Del sistema' : 'Propio'}</td>
              <td>{channel.active ? 'Vigente' : 'Retirado'}</td>
              <td className="table__number">
                <Button variant="quiet" onClick={() => void toggle(channel)}>
                  {channel.active ? 'Retirar' : 'Reactivar'}
                </Button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>

      <form className="form" onSubmit={add}>
        <h2>Agregar un canal propio</h2>
        <div className="form__row">
          <Field label="Clave" type="text" value={key} onChange={setKey} autoComplete="off" />
          <Field label="Nombre" type="text" value={name} onChange={setName} autoComplete="off" />
        </div>
        <div className="form__actions">
          <Button type="submit" loading={busy}>
            Agregar canal
          </Button>
        </div>
      </form>
    </article>
  )
}
