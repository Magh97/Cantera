import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'
import { Icon } from '../components/Icon'

interface Plan {
  name: CopyKey
  tag: CopyKey
  price: CopyKey
  bullets: CopyKey[]
  popular?: boolean
  featured?: boolean
  cta: CopyKey
}

const plans: Plan[] = [
  {
    name: 'price.p1n',
    tag: 'price.p1t',
    price: 'price.p1Price',
    bullets: ['price.p1b1', 'price.p1b2', 'price.p1b3', 'price.p1b4'],
    cta: 'cta.demo',
  },
  {
    name: 'price.p2n',
    tag: 'price.p2t',
    price: 'price.p2Price',
    bullets: ['price.p2b1', 'price.p2b2', 'price.p2b3', 'price.p2b4'],
    popular: true,
    featured: true,
    cta: 'cta.demo',
  },
  {
    name: 'price.p3n',
    tag: 'price.p3t',
    price: 'price.p3Price',
    bullets: ['price.p3b1', 'price.p3b2', 'price.p3b3', 'price.p3b4'],
    cta: 'cta.sales',
  },
]

export function Pricing() {
  const { t } = useLanguage()

  return (
    <section className="pricing-section" id="precios">
      <div className="wrapper">
        <div className="centered-header">
          <h2 className="sec-title">{t('price.title')}</h2>
          <p className="sec-desc">{t('price.desc')}</p>
          <p className="placeholder-note">{t('price.note')}</p>
        </div>

        <div className="pricing-grid">
          {plans.map((plan) => (
            <article className={plan.featured ? 'plan-card plan-card--featured' : 'plan-card'} key={plan.name}>
              <div className="plan-header">
                <div>
                  <div className="plan-name">{t(plan.name)}</div>
                  <div className="plan-tag">{t(plan.tag)}</div>
                </div>
                {plan.popular ? <span className="popular-badge">{t('price.popular')}</span> : null}
              </div>
              <div className="plan-body">
                <div className="plan-price">{t(plan.price)}</div>
                <ul className="plan-list">
                  {plan.bullets.map((bullet) => (
                    <li key={bullet}>
                      <span className="plan-check" aria-hidden="true">
                        <Icon name="check" size={11} />
                      </span>
                      {t(bullet)}
                    </li>
                  ))}
                </ul>
                <a href="#demo" className={plan.featured ? 'btn btn-white plan-btn' : 'btn btn-outline plan-btn'}>
                  {t(plan.cta)}
                </a>
              </div>
            </article>
          ))}
        </div>
      </div>
    </section>
  )
}
