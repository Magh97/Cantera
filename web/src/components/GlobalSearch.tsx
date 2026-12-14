import { useEffect, useRef, useState, type KeyboardEvent } from 'react'
import { useNavigate } from 'react-router'
import { search, type SearchHit, type SearchKind } from '../api/search'
import { currentToken } from '../api/session'
import { t } from '../i18n/language'

const groups: { kind: SearchKind; label: string }[] = [
  { kind: 'request', label: t('Solicitudes', 'Requests') },
  { kind: 'candidate', label: t('Prospectos', 'Prospects') },
  { kind: 'vacancy', label: t('Vacantes', 'Vacancies') },
  { kind: 'employee', label: t('Empleados', 'Employees') },
]

/**
 * UI.md section 1, the topbar's global search. Two characters, a 200 ms pause and three families:
 * candidates, vacancies and employees. The panel is a menu, not a report — five rows per family —
 * and the keyboard path is the same as the pointer path: arrows move, Enter opens, Escape closes.
 */
export function GlobalSearch({
  id = 'global-search',
  placeholder,
}: {
  id?: string
  placeholder?: string
} = {}) {
  const navigate = useNavigate()
  const [term, setTerm] = useState('')
  const [hits, setHits] = useState<SearchHit[]>([])
  const [open, setOpen] = useState(false)
  const [active, setActive] = useState(-1)
  const [loading, setLoading] = useState(false)
  const box = useRef<HTMLDivElement>(null)

  useEffect(() => {
    const clean = term.trim()

    if (clean.length < 2) {
      setHits([])
      setOpen(false)
      setLoading(false)
      return
    }

    let alive = true
    setLoading(true)

    const timer = window.setTimeout(() => {
      search(currentToken(), clean)
        .then((result) => {
          if (!alive) {
            return
          }

          setHits(result.hits)
          setActive(-1)
          setOpen(true)
          setLoading(false)
        })
        .catch(() => {
          if (!alive) {
            return
          }

          setHits([])
          setLoading(false)
        })
    }, 200)

    return () => {
      alive = false
      window.clearTimeout(timer)
    }
  }, [term])

  useEffect(() => {
    function onPointerDown(event: PointerEvent) {
      if (box.current && !box.current.contains(event.target as Node)) {
        setOpen(false)
      }
    }

    document.addEventListener('pointerdown', onPointerDown)
    return () => document.removeEventListener('pointerdown', onPointerDown)
  }, [])

  function go(hit: SearchHit) {
    setOpen(false)
    setTerm('')
    setHits([])
    navigate(href(hit))
  }

  function onKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    if (event.key === 'Escape') {
      setOpen(false)
      return
    }

    if (!open || hits.length === 0) {
      return
    }

    if (event.key === 'ArrowDown') {
      event.preventDefault()
      setActive((current) => (current + 1) % hits.length)
    } else if (event.key === 'ArrowUp') {
      event.preventDefault()
      setActive((current) => (current - 1 + hits.length) % hits.length)
    } else if (event.key === 'Enter') {
      event.preventDefault()
      go(hits[active >= 0 ? active : 0])
    }
  }

  return (
    <div className="search" ref={box}>
      <label className="visually-hidden" htmlFor={id}>
        {t('Buscar', 'Search')}
      </label>
      <input
        id={id}
        className="field__input search__input"
        type="search"
        role="combobox"
        aria-expanded={open}
        aria-controls={`${id}-results`}
        aria-autocomplete="list"
        aria-activedescendant={open && active >= 0 ? `${id}-hit-${active}` : undefined}
        placeholder={placeholder ?? t(
          'Buscar solicitud, prospecto, vacante o empleado',
          'Search request, prospect, vacancy or employee',
        )}
        value={term}
        onChange={(event) => setTerm(event.target.value)}
        onFocus={() => {
          if (hits.length > 0) {
            setOpen(true)
          }
        }}
        onKeyDown={onKeyDown}
      />

      {open ? (
        <div
          className="search__panel"
          id={`${id}-results`}
          role="listbox"
          aria-label={t('Resultados', 'Results')}
        >
          {loading ? <p className="search__empty">{t('Buscando…', 'Searching…')}</p> : null}
          {!loading && hits.length === 0 ? (
            <p className="search__empty">
              {t(
                'Ningún registro coincide. Prueba con un folio, un nombre o un puesto.',
                'No record matches. Try a folio, a name or a title.',
              )}
            </p>
          ) : null}

          {!loading
            ? groups.map((group) => {
                const rows = hits.filter((hit) => hit.kind === group.kind)

                if (rows.length === 0) {
                  return null
                }

                return (
                  <div className="search__group" role="group" aria-label={group.label} key={group.kind}>
                    <p className="search__group-title">{group.label}</p>
                    {rows.map((hit) => {
                      const index = hits.indexOf(hit)

                      return (
                        <button
                          type="button"
                          role="option"
                          id={`${id}-hit-${index}`}
                          aria-selected={index === active}
                          className="search__item"
                          key={`${hit.kind}-${hit.id}`}
                          onMouseEnter={() => setActive(index)}
                          onClick={() => go(hit)}
                        >
                          <span className="search__item-title">{hit.title}</span>
                          <span className="search__item-sub">{hit.subtitle}</span>
                        </button>
                      )
                    })}
                  </div>
                )
              })
            : null}
        </div>
      ) : null}
    </div>
  )
}

function href(hit: SearchHit): string {
  if (hit.kind === 'request') {
    return `/solicitudes/${hit.id}`
  }

  if (hit.kind === 'candidate') {
    return `/candidatos/${hit.id}`
  }

  if (hit.kind === 'vacancy') {
    return `/vacantes/${hit.id}`
  }

  return `/catalogos/personal/${hit.id}`
}
