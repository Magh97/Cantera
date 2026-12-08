import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'
import { Icon } from '../components/Icon'

export function Hero() {
  const { t } = useLanguage()

  return (
    <section className="hero">
      <div className="hero-left">
        <h1 className="hero-headline">
          <span className="hero-line-mask">
            <span className="hero-line">{t('hero.title1')}</span>
          </span>
          <span className="hero-line-mask">
            <span className="hero-line hero-line--2">{t('hero.title2')}</span>
          </span>
        </h1>
        <p className="hero-lead">{t('hero.lead')}</p>
        <div className="hero-actions">
          <a href="#demo" className="btn btn-dark">
            {t('cta.demo')}
            <Icon name="arrow" size={15} />
          </a>
          <a href="#como-funciona" className="btn btn-outline">
            {t('cta.flow')}
          </a>
        </div>
      </div>

      <div className="hero-right">
        {/* A CSS-built quarry texture instead of a hotlinked stock photo: own asset, no CLS, no
            licence risk. The approval card on top carries the meaning. */}
        <div className="quarry" aria-hidden="true" />
        <figure className="approval-card" aria-label={t('hero.figCaption')}>
          <div className="approval-head">
            <span className="approval-check-circle" aria-hidden="true">
              <Icon name="check" size={14} />
            </span>
            <span className="approval-title">{t('hero.cardTitle')}</span>
          </div>

          <div className="approval-chain">
            <div className="chain-node" style={{ animationDelay: '0.45s' }}>
              <span className="chain-avatar chain-avatar--olive">CJ</span>
              <span className="chain-label">{t('hero.chainReq')}</span>
            </div>
            <div className="chain-connector" style={{ animationDelay: '0.65s' }}>
              <span className="chain-connector-line" />
            </div>
            <div className="chain-node" style={{ animationDelay: '0.85s' }}>
              <span className="chain-avatar chain-avatar--charcoal">MR</span>
              <span className="chain-label">{t('hero.chainRev')}</span>
            </div>
            <div className="chain-connector" style={{ animationDelay: '1.05s' }}>
              <span className="chain-connector-line" />
            </div>
            <div className="chain-node" style={{ animationDelay: '1.25s' }}>
              <span className="chain-avatar chain-avatar--done">
                DS <Icon name="check" size={9} />
              </span>
              <span className="chain-label">{t('hero.chainApp')}</span>
            </div>
          </div>

          <div className="approval-panel">
            <div className="approval-panel-title">{t('hero.panelTitle')}</div>
            <div className="approval-panel-meta">{t('hero.panelMeta')}</div>
          </div>
        </figure>
      </div>
    </section>
  )
}

const problemItems: { icon: 'mail' | 'shield' | 'clock'; title: CopyKey; body: CopyKey }[] = [
  { icon: 'mail', title: 'problem.i1t', body: 'problem.i1d' },
  { icon: 'shield', title: 'problem.i2t', body: 'problem.i2d' },
  { icon: 'clock', title: 'problem.i3t', body: 'problem.i3d' },
]

export function Problem() {
  const { t } = useLanguage()

  return (
    <section className="problem-section" id="problema">
      <div className="wrapper">
        <div className="problem-grid">
          <div>
            <h2 className="problem-title">
              {t('problem.title1')}
              <br />
              {t('problem.title2')}
            </h2>
            <p className="sec-desc">{t('problem.desc')}</p>
          </div>
          <div className="problem-list">
            {problemItems.map((item) => (
              <div className="problem-row" key={item.title}>
                <span className="icon-sq" aria-hidden="true">
                  <Icon name={item.icon} size={16} />
                </span>
                <div>
                  <h3>{t(item.title)}</h3>
                  <p>{t(item.body)}</p>
                </div>
              </div>
            ))}
          </div>
        </div>
      </div>
    </section>
  )
}

const pillars: { icon: 'check' | 'layers' | 'users'; title: CopyKey; body: CopyKey }[] = [
  { icon: 'check', title: 'solution.p1t', body: 'solution.p1d' },
  { icon: 'layers', title: 'solution.p2t', body: 'solution.p2d' },
  { icon: 'users', title: 'solution.p3t', body: 'solution.p3d' },
]

export function Solution() {
  const { t } = useLanguage()

  return (
    <section className="pillars-section" id="solucion">
      <div className="wrapper">
        <div className="section-header-row">
          <div className="section-header-text">
            <h2 className="sec-title">{t('solution.title')}</h2>
            <p className="sec-desc">{t('solution.desc')}</p>
          </div>
          <div className="text-links-row">
            <a href="#demo" className="text-link-arrow">
              {t('cta.demo')}
              <Icon name="arrow" size={14} />
            </a>
          </div>
        </div>

        <div className="pillars-grid">
          {pillars.map((pillar) => (
            <article className="pillar-card" key={pillar.title}>
              <span className="pillar-icon" aria-hidden="true">
                <Icon name={pillar.icon} size={16} />
              </span>
              <h3>{t(pillar.title)}</h3>
              <p>{t(pillar.body)}</p>
            </article>
          ))}
        </div>
      </div>
    </section>
  )
}
