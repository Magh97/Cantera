import { useEffect, useRef, useState } from 'react'
import { useNavigate, useParams } from 'react-router'
import { ApiFailure } from '../../api/client'
import {
  createTemplate,
  getTemplate,
  listActivePositions,
  reviseTemplate,
  type JobTemplate,
  type PositionOption,
  type TemplateSkill,
} from '../../api/catalogs'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Field } from '../../components/Field'
import { money } from '../../i18n/labels'
import { t } from '../../i18n/language'
import { CatalogsNav } from '../catalogs/CatalogsNav'

interface Draft {
  name: string
  purpose: string
  description: string
  positionId: string
  salaryMin: string
  salaryMax: string
  responsibilities: string[]
  skills: TemplateSkill[]
}

const EMPTY: Draft = {
  name: '',
  purpose: '',
  description: '',
  positionId: '',
  salaryMin: '',
  salaryMax: '',
  responsibilities: [''],
  skills: [],
}

function drafKey(id: string | undefined) {
  return `cantera.template-draft.${id ?? 'nueva'}`
}

function moneyInput(value: string): string {
  const amount = Number.parseFloat(value)

  if (!Number.isFinite(amount)) {
    return ''
  }

  // The API speaks numeric(19,4); an input that shows 18000.0000 looks like a bug to the person
  // editing it, so the four decimals are trimmed for the field and kept in the database.
  return Number.isInteger(amount) ? String(amount) : amount.toFixed(2)
}

function fromTemplate(template: JobTemplate): Draft {
  return {
    name: template.name,
    purpose: template.purpose,
    description: template.description,
    positionId: template.positionId,
    salaryMin: moneyInput(template.salaryMin),
    salaryMax: moneyInput(template.salaryMax),
    responsibilities: template.responsibilities.length > 0 ? template.responsibilities : [''],
    skills: template.skills,
  }
}

/**
 * UI.md section 6. Three things the specification demands and this screen keeps: the draft
 * survives navigating away and says so, the responsibilities reorder with the keyboard, and a band
 * the API refuses lands on the field that has to be fixed.
 */
export function TemplateEditor() {
  const { id } = useParams()
  const navigate = useNavigate()

  const [draft, setDraft] = useState<Draft>(EMPTY)
  const [template, setTemplate] = useState<JobTemplate | null>(null)
  const [positions, setPositions] = useState<PositionOption[]>([])
  const [loading, setLoading] = useState(true)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [fieldError, setFieldError] = useState<string | null>(null)
  const [restored, setRestored] = useState(false)
  const [saving, setSaving] = useState(false)

  const maxRef = useRef<HTMLInputElement | null>(null)

  useEffect(() => {
    let alive = true

    Promise.all([listActivePositions(currentToken()), id ? getTemplate(currentToken(), id) : Promise.resolve(null)])
      .then(([available, loaded]) => {
        if (!alive) {
          return
        }

        setPositions(available)
        setTemplate(loaded)

        const base = loaded ? fromTemplate(loaded) : { ...EMPTY, positionId: available[0]?.id ?? '' }
        const saved = sessionStorage.getItem(drafKey(id))

        if (saved) {
          setDraft(JSON.parse(saved) as Draft)
          setRestored(true)
        } else {
          setDraft(base)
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
  }, [id])

  function update(patch: Partial<Draft>) {
    setDraft((current) => {
      const next = { ...current, ...patch }
      sessionStorage.setItem(drafKey(id), JSON.stringify(next))
      return next
    })
  }

  function move(index: number, by: number) {
    const target = index + by

    if (target < 0 || target >= draft.responsibilities.length) {
      return
    }

    const next = [...draft.responsibilities]
    const [line] = next.splice(index, 1)
    next.splice(target, 0, line)
    update({ responsibilities: next })
  }

  async function save() {
    setSaving(true)
    setFailure(null)
    setFieldError(null)

    const payload = {
      name: draft.name,
      purpose: draft.purpose,
      description: draft.description,
      positionId: draft.positionId,
      salaryMin: Number.parseFloat(draft.salaryMin || '0'),
      salaryMax: Number.parseFloat(draft.salaryMax || '0'),
      responsibilities: draft.responsibilities.filter((line) => line.trim().length > 0),
      skills: draft.skills.filter((skill) => skill.name.trim().length > 0),
    }

    try {
      const saved = id
        ? await reviseTemplate(currentToken(), id, payload)
        : await createTemplate(currentToken(), payload)

      sessionStorage.removeItem(drafKey(id))
      navigate(`/catalogos?guardada=${saved.version}`)
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)

        if (error.code === 'SALARY_BAND_INVALID') {
          setFieldError(error.message)
          maxRef.current?.focus()
        }
      }
    } finally {
      setSaving(false)
    }
  }

  if (loading) {
    return (
      <article className="page" aria-busy="true">
        <span className="skeleton skeleton--title" />
        <span className="skeleton skeleton--field" />
        <span className="skeleton skeleton--field" />
      </article>
    )
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{id ? t('Editar plantilla', 'Edit template') : t('Nueva plantilla', 'New template')}</h1>
          <p className="meta">
            {template
              ? t(
                  `Versión ${template.version}. Al guardar se crea la versión ${template.version + 1}; las vacantes existentes conservan la suya.`,
                  `Version ${template.version}. Saving creates version ${template.version + 1}; existing vacancies keep theirs.`,
                )
              : t(
                  'La primera versión de un puesto: propósito, banda, responsabilidades y competencias.',
                  'The first version of a job: purpose, band, responsibilities and skills.',
                )}
          </p>
        </div>
      </header>

      <CatalogsNav />

      {restored ? (
        <p className="note">{t('Se restauró el borrador que quedó de tu última visita.', 'The draft left from your last visit was restored.')}</p>
      ) : null}
      <p className="note">
        {t('El borrador se guarda mientras trabajas, así que puedes salir y volver.', 'The draft is saved as you work, so you can leave and come back.')}
      </p>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'SALARY_BAND_INVALID'
              ? t('La banda está invertida: el máximo tiene que ser mayor o igual al mínimo.', 'The band is inverted: the maximum must be greater than or equal to the minimum.')
              : failure.code === 'NETWORK_UNREACHABLE'
                ? t('Sin conexión con el servidor.', 'No connection to the server.')
                : t('No se pudo guardar la plantilla.', 'The template could not be saved.')
          }
        />
      ) : null}

      <form
        className="form"
        onSubmit={(event) => {
          event.preventDefault()
          void save()
        }}
      >
        <Field label={t('Nombre de la plantilla', 'Template name')} type="text" value={draft.name} onChange={(name) => update({ name })} autoComplete="off" />
        <Field label={t('Propósito', 'Purpose')} type="text" value={draft.purpose} onChange={(purpose) => update({ purpose })} autoComplete="off" />

        <div className="field">
          <label className="field__label" htmlFor="descripcion">
            {t('Descripción', 'Description')}
          </label>
          <textarea
            id="descripcion"
            className="field__input field__textarea"
            rows={6}
            value={draft.description}
            onChange={(event) => update({ description: event.target.value })}
            required
          />
        </div>

        <div className="field">
          <label className="field__label" htmlFor="puesto">
            {t('Puesto', 'Job')}
          </label>
          <select
            id="puesto"
            className="field__input"
            value={draft.positionId}
            onChange={(event) => update({ positionId: event.target.value })}
            required
          >
            <option value="">{t('Elige un puesto', 'Choose a job')}</option>
            {positions.map((position) => (
              <option key={position.id} value={position.id}>
                {position.title} · {position.code}
              </option>
            ))}
          </select>
        </div>

        <div className="form__row">
          <Field
            label={t('Sueldo mínimo mensual', 'Minimum monthly salary')}
            type="text"
            value={draft.salaryMin}
            onChange={(salaryMin) => update({ salaryMin })}
            autoComplete="off"
          />
          <Field
            label={t('Sueldo máximo mensual', 'Maximum monthly salary')}
            type="text"
            value={draft.salaryMax}
            onChange={(salaryMax) => update({ salaryMax })}
            autoComplete="off"
            error={fieldError ?? undefined}
            inputRef={maxRef}
          />
        </div>
        <p className="meta">
          {t('Banda actual:', 'Current band:')} {money(draft.salaryMin || '0')} – {money(draft.salaryMax || '0')}
        </p>

        <section className="form__section" aria-labelledby="responsabilidades">
          <h2 id="responsabilidades">{t('Responsabilidades', 'Responsibilities')}</h2>
          <p className="meta">
            {t('El orden es el que se lee. Se reordena con las flechas, sin ratón.', 'The order is the reading order. Reorder with the arrow buttons, no mouse needed.')}
          </p>

          <ol className="reorder">
            {draft.responsibilities.map((line, index) => (
              <li key={index} className="reorder__item">
                <span className="mono reorder__index" aria-hidden="true">
                  {index + 1}
                </span>
                <input
                  className="field__input"
                  value={line}
                  aria-label={t(`Responsabilidad ${index + 1}`, `Responsibility ${index + 1}`)}
                  onChange={(event) => {
                    const next = [...draft.responsibilities]
                    next[index] = event.target.value
                    update({ responsibilities: next })
                  }}
                />
                <button
                  type="button"
                  className="reorder__button"
                  aria-label={t(`Subir responsabilidad ${index + 1}`, `Move responsibility ${index + 1} up`)}
                  onClick={() => move(index, -1)}
                  disabled={index === 0}
                >
                  ↑
                </button>
                <button
                  type="button"
                  className="reorder__button"
                  aria-label={t(`Bajar responsabilidad ${index + 1}`, `Move responsibility ${index + 1} down`)}
                  onClick={() => move(index, 1)}
                  disabled={index === draft.responsibilities.length - 1}
                >
                  ↓
                </button>
                <button
                  type="button"
                  className="reorder__button"
                  aria-label={t(`Quitar responsabilidad ${index + 1}`, `Remove responsibility ${index + 1}`)}
                  onClick={() => update({ responsibilities: draft.responsibilities.filter((_, at) => at !== index) })}
                >
                  ×
                </button>
              </li>
            ))}
          </ol>

          <Button variant="quiet" onClick={() => update({ responsibilities: [...draft.responsibilities, ''] })}>
            {t('Agregar responsabilidad', 'Add responsibility')}
          </Button>
        </section>

        <section className="form__section" aria-labelledby="competencias">
          <h2 id="competencias">{t('Competencias', 'Skills')}</h2>
          <p className="meta">
            {t('Una competencia obligatoria puede descartar a un candidato en el filtro.', 'A mandatory skill can rule a candidate out in the filter.')}
          </p>

          <ol className="reorder">
            {draft.skills.map((skill, index) => (
              <li key={index} className="reorder__item">
                <input
                  className="field__input"
                  value={skill.name}
                  aria-label={t(`Competencia ${index + 1}`, `Skill ${index + 1}`)}
                  onChange={(event) => {
                    const next = [...draft.skills]
                    next[index] = { ...skill, name: event.target.value }
                    update({ skills: next })
                  }}
                />
                <label className="checkbox">
                  <input
                    type="checkbox"
                    checked={skill.required}
                    onChange={(event) => {
                      const next = [...draft.skills]
                      next[index] = { ...skill, required: event.target.checked }
                      update({ skills: next })
                    }}
                  />
                  {t('Obligatoria', 'Mandatory')}
                </label>
                <button
                  type="button"
                  className="reorder__button"
                  aria-label={t(`Quitar competencia ${index + 1}`, `Remove skill ${index + 1}`)}
                  onClick={() => update({ skills: draft.skills.filter((_, at) => at !== index) })}
                >
                  ×
                </button>
              </li>
            ))}
          </ol>

          <Button variant="quiet" onClick={() => update({ skills: [...draft.skills, { name: '', required: true }] })}>
            {t('Agregar competencia', 'Add skill')}
          </Button>
        </section>

        <div className="form__actions">
          <Button type="submit" loading={saving}>
            {id ? t('Guardar como nueva versión', 'Save as new version') : t('Guardar plantilla', 'Save template')}
          </Button>
          <Button variant="quiet" onClick={() => navigate('/catalogos')}>
            {t('Volver al catálogo', 'Back to the catalogue')}
          </Button>
        </div>
      </form>
    </article>
  )
}
