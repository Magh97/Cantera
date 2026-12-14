import { useEffect, useMemo, useState } from 'react'
import { ApiFailure } from '../../api/client'
import {
  createPublicationTemplate,
  listChannels,
  listPublicationTemplates,
  placeholders,
  updatePublicationTemplate,
  type Channel,
  type PublicationTemplate,
} from '../../api/publications'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { Table } from '../../components/Table'
import { t } from '../../i18n/language'
import { CatalogsNav } from './CatalogsNav'

interface Draft {
  id: string | null
  channelId: string
  name: string
  titlePattern: string
  bodyTemplate: string
  characterLimit: string
  requiredFields: string[]
}

const EMPTY: Draft = {
  id: null,
  channelId: '',
  name: '',
  titlePattern: '',
  bodyTemplate: '',
  characterLimit: '400',
  requiredFields: [],
}

/**
 * UI.md section 6: the character counter uses the real limit of the channel, and the save is
 * blocked before it is attempted. The count is what a reader sees — the placeholders replaced by
 * their names — because a counter that measures something else is a counter that lies.
 */
export function PublicationTemplatesScreen() {
  const [templates, setTemplates] = useState<PublicationTemplate[]>([])
  const [channels, setChannels] = useState<Channel[]>([])
  const [draft, setDraft] = useState<Draft>(EMPTY)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [busy, setBusy] = useState(false)
  const [saved, setSaved] = useState<string | null>(null)

  useEffect(() => {
    Promise.all([listPublicationTemplates(currentToken()), listChannels(currentToken())])
      .then(([loaded, available]) => {
        setTemplates(loaded)
        setChannels(available)
        setDraft((current) => ({ ...current, channelId: current.channelId || available[0]?.id || '' }))
      })
      .catch((error) => setFailure(error instanceof ApiFailure ? error : null))
  }, [])

  const used = useMemo(
    () => placeholders(`${draft.titlePattern}\n${draft.bodyTemplate}`),
    [draft.titlePattern, draft.bodyTemplate],
  )

  const rendered = useMemo(() => {
    const replace = (pattern: string) => pattern.replace(/\{([a-zA-Z][a-zA-Z0-9_]*)\}/g, (_, name: string) => name)
    return `${replace(draft.titlePattern)}\n${replace(draft.bodyTemplate)}`.trim()
  }, [draft.titlePattern, draft.bodyTemplate])

  const limit = Number.parseInt(draft.characterLimit || '0', 10) || 0
  const length = [...rendered].length
  const over = limit > 0 && length > limit
  const channelName = channels.find((channel) => channel.id === draft.channelId)?.name ?? t('el canal', 'the channel')

  function update(patch: Partial<Draft>) {
    setDraft((current) => ({ ...current, ...patch }))
    setSaved(null)
  }

  function edit(template: PublicationTemplate) {
    setDraft({
      id: template.id,
      channelId: template.channelId,
      name: template.name,
      titlePattern: template.titlePattern,
      bodyTemplate: template.bodyTemplate,
      characterLimit: String(template.characterLimit),
      requiredFields: template.requiredFields,
    })
    setSaved(null)
  }

  async function save(event: React.FormEvent) {
    event.preventDefault()

    if (over) {
      return
    }

    setBusy(true)
    setFailure(null)

    const payload = {
      channelId: draft.channelId,
      name: draft.name,
      titlePattern: draft.titlePattern,
      bodyTemplate: draft.bodyTemplate,
      characterLimit: limit,
      requiredFields: draft.requiredFields,
    }

    try {
      if (draft.id) {
        await updatePublicationTemplate(currentToken(), draft.id, payload)
      } else {
        await createPublicationTemplate(currentToken(), payload)
      }

      setTemplates(await listPublicationTemplates(currentToken()))
      setDraft({ ...EMPTY, channelId: draft.channelId })
      setSaved(t('Plantilla guardada.', 'Template saved.'))
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Plantillas de publicación', 'Publication templates')}</h1>
          <p className="meta">
            {t(
              'El texto que se pega en cada canal. Los marcadores entre llaves se sustituyen al publicar una vacante.',
              'The text that gets pasted into each channel. The placeholders in braces are replaced when a vacancy is published.',
            )}
          </p>
        </div>
      </header>

      <CatalogsNav />

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'PUBLICATION_TOO_LONG'
              ? t('El texto no cabe en el límite del canal.', 'The text does not fit within the channel limit.')
              : t('No se pudo guardar la plantilla de publicación.', 'The publication template could not be saved.')
          }
        />
      ) : null}

      {saved ? <p className="note">{saved}</p> : null}

      <Table>
        <caption className="visually-hidden">{t('Plantillas de publicación', 'Publication templates')}</caption>
        <thead>
          <tr>
            <th scope="col">{t('Plantilla', 'Template')}</th>
            <th scope="col">{t('Canal', 'Channel')}</th>
            <th scope="col" className="table__number">{t('Límite', 'Limit')}</th>
            <th scope="col">{t('Campos', 'Fields')}</th>
            <th scope="col">{t('Acciones', 'Actions')}</th>
          </tr>
        </thead>
        <tbody>
          {templates.length === 0 ? (
            <tr>
              <td colSpan={5} className="meta">
                {t(
                  'Ninguna plantilla todavía. La primera define cómo se ve una vacante en su canal.',
                  'No templates yet. The first one defines how a vacancy looks in its channel.',
                )}
              </td>
            </tr>
          ) : null}
          {templates.map((template) => (
            <tr key={template.id}>
              <td>{template.name}</td>
              <td className="mono">{template.channelKey}</td>
              <td className="table__number mono">{template.characterLimit}</td>
              <td className="mono">{template.requiredFields.join(', ') || '—'}</td>
              <td className="table__number">
                <Button variant="quiet" onClick={() => edit(template)}>
                  {t('Editar', 'Edit')}
                </Button>
              </td>
            </tr>
          ))}
        </tbody>
      </Table>

      <form className="form" onSubmit={save}>
        <h2>{draft.id ? t('Editar plantilla', 'Edit template') : t('Nueva plantilla', 'New template')}</h2>

        <div className="form__row">
          <div className="field">
            <label className="field__label" htmlFor="canal">
              {t('Canal', 'Channel')}
            </label>
            <select
              id="canal"
              className="field__input"
              value={draft.channelId}
              onChange={(event) => update({ channelId: event.target.value })}
              required
            >
              {channels.map((channel) => (
                <option key={channel.id} value={channel.id}>
                  {channel.name}
                </option>
              ))}
            </select>
          </div>
          <Field label={t('Nombre', 'Name')} type="text" value={draft.name} onChange={(name) => update({ name })} autoComplete="off" />
        </div>

        <Field
          label={t('Título', 'Title')}
          type="text"
          value={draft.titlePattern}
          onChange={(titlePattern) => update({ titlePattern })}
          autoComplete="off"
        />

        <div className="field">
          <label className="field__label" htmlFor="cuerpo">
            {t('Cuerpo', 'Body')}
          </label>
          <textarea
            id="cuerpo"
            className="field__input field__textarea"
            rows={8}
            value={draft.bodyTemplate}
            onChange={(event) => update({ bodyTemplate: event.target.value })}
            required
          />
        </div>

        <div className="form__row">
          <Field
            label={t('Límite del canal', 'Channel limit')}
            type="text"
            value={draft.characterLimit}
            onChange={(characterLimit) => update({ characterLimit })}
            autoComplete="off"
          />
          <div className="counter" aria-live="polite">
            <p className={over ? 'counter__value counter__value--over mono' : 'counter__value mono'}>
              {length} / {limit} {t('caracteres', 'characters')}
            </p>
            {over ? (
              <p className="field__error">
                {t(
                  `El texto pasa el límite de ${channelName}: ${length} de ${limit} caracteres.`,
                  `The text exceeds ${channelName}'s limit: ${length} of ${limit} characters.`,
                )}
              </p>
            ) : null}
          </div>
        </div>

        {used.length > 0 ? (
          <fieldset className="form__section">
            <legend className="field__label">{t('Campos que la vacante debe dar', 'Fields the vacancy must provide')}</legend>
            <p className="meta">
              {t(
                'Solo los marcadores que el texto usa; el resto no se pide.',
                'Only the placeholders the text uses; the rest are not requested.',
              )}
            </p>
            <div className="checks">
              {used.map((field) => (
                <label key={field} className="checkbox">
                  <input
                    type="checkbox"
                    checked={draft.requiredFields.includes(field)}
                    onChange={(event) =>
                      update({
                        requiredFields: event.target.checked
                          ? [...draft.requiredFields, field]
                          : draft.requiredFields.filter((item) => item !== field),
                      })
                    }
                  />
                  <span className="mono">{field}</span>
                </label>
              ))}
            </div>
          </fieldset>
        ) : null}

        <p className="meta mono preview">
          {rendered || t('El texto renderizado aparecerá aquí.', 'The rendered text will appear here.')}
        </p>

        <div className="form__actions">
          <Button type="submit" loading={busy} disabled={over}>
            {draft.id ? t('Guardar cambios', 'Save changes') : t('Guardar plantilla', 'Save template')}
          </Button>
          {draft.id ? (
            <Button variant="quiet" onClick={() => setDraft({ ...EMPTY, channelId: draft.channelId })}>
              {t('Cancelar edición', 'Cancel editing')}
            </Button>
          ) : null}
        </div>
      </form>
    </article>
  )
}
