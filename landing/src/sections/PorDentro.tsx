import { useRef, useState, type MouseEvent, type SyntheticEvent } from 'react'
import { asset } from '../asset'
import { Icon } from '../components/Icon'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

interface Shot {
  image: string
  width: number
  height: number
  title: CopyKey
  desc: CopyKey
}

const shots: Shot[] = [
  {
    image: '/product/aprobacion.png',
    width: 1440,
    height: 900,
    title: 'porDentro.shot1Title',
    desc: 'porDentro.shot1Desc',
  },
  {
    image: '/product/embudo.png',
    width: 1440,
    height: 900,
    title: 'porDentro.shot2Title',
    desc: 'porDentro.shot2Desc',
  },
  {
    image: '/product/colocaciones.png',
    width: 1440,
    height: 900,
    title: 'porDentro.shot3Title',
    desc: 'porDentro.shot3Desc',
  },
]

/**
 * Real product screens, enlarged in a native modal dialog. The dialog closes with its button,
 * the Escape key or a click on the backdrop, and returns focus to the button that opened it.
 */
export function PorDentro() {
  const { t } = useLanguage()
  const dialogRef = useRef<HTMLDialogElement>(null)
  const [activeIndex, setActiveIndex] = useState(0)

  const openAt = (index: number) => {
    setActiveIndex(index)
    dialogRef.current?.showModal()
  }

  const close = () => {
    dialogRef.current?.close()
  }

  const onCancel = (event: SyntheticEvent<HTMLDialogElement>) => {
    event.preventDefault()
    close()
  }

  const onDialogClick = (event: MouseEvent<HTMLDialogElement>) => {
    if (event.target === event.currentTarget) {
      close()
    }
  }

  const active = shots[activeIndex]

  return (
    <section className="inside" id="por-dentro" aria-labelledby="inside-title">
      <div className="wrap">
        <header className="section-head">
          <p className="section-kicker">{t('porDentro.eyebrow')}</p>
          <h2 className="sec-title" id="inside-title">
            {t('porDentro.title')}
          </h2>
          <p className="sec-desc">{t('porDentro.lead')}</p>
        </header>

        <div className="inside__grid">
          <figure className="inside__main">
            <button
              type="button"
              className="figure-button"
              onClick={() => openAt(0)}
              aria-label={t('porDentro.open')}
            >
              <img
                src={asset(shots[0].image)}
                alt={t(shots[0].title)}
                width={shots[0].width}
                height={shots[0].height}
              />
            </button>
            <figcaption>
              <strong>{t(shots[0].title)}</strong>
              <span>{t(shots[0].desc)}</span>
              <span className="figure-meta">{t('porDentro.meta')}</span>
            </figcaption>
          </figure>

          <div className="inside__side">
            {shots.slice(1).map((shot, offset) => {
              const index = offset + 1
              return (
                <figure key={shot.image}>
                  <button
                    type="button"
                    className="figure-button"
                    onClick={() => openAt(index)}
                    aria-label={`${t('porDentro.open')}: ${t(shot.title)}`}
                  >
                    <img
                      src={asset(shot.image)}
                      alt={t(shot.title)}
                      width={shot.width}
                      height={shot.height}
                    />
                  </button>
                  <figcaption>
                    <strong>{t(shot.title)}</strong>
                    <span>{t(shot.desc)}</span>
                    <span className="figure-meta">{t('porDentro.meta')}</span>
                  </figcaption>
                </figure>
              )
            })}
          </div>
        </div>
      </div>

      <dialog
        ref={dialogRef}
        className="shot-dialog"
        aria-label={t('porDentro.dialogLabel')}
        onCancel={onCancel}
        onClick={onDialogClick}
      >
        <div className="shot-dialog__body">
          <div className="shot-dialog__head">
            <div>
              <h3>{t(active.title)}</h3>
              <p>{t(active.desc)}</p>
            </div>
            <button
              type="button"
              className="shot-dialog__close btn btn--outline"
              onClick={close}
            >
              <Icon name="close" size={16} />
              {t('porDentro.close')}
            </button>
          </div>
          <img
            src={asset(active.image)}
            alt={t(active.title)}
            width={active.width}
            height={active.height}
          />
          <p className="figure-meta">{t('porDentro.meta')}</p>
        </div>
      </dialog>
    </section>
  )
}
