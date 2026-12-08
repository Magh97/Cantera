import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'
import { Icon } from '../components/Icon'

const benefits: CopyKey[] = ['impact.b1', 'impact.b2', 'impact.b3', 'impact.b4']

const testimonials: { quote: CopyKey; role: CopyKey }[] = [
  { quote: 'test.q1', role: 'test.r1' },
  { quote: 'test.q2', role: 'test.r2' },
  { quote: 'test.q3', role: 'test.r3' },
]

export function Impact() {
  const { t } = useLanguage()

  return (
    <section className="impact-section">
      <div className="wrapper">
        <h2 className="sec-title">{t('impact.title')}</h2>
        <p className="sec-desc">{t('impact.desc')}</p>
        <div className="benefits-grid">
          {benefits.map((key) => (
            <article className="benefit-card" key={key}>
              <span className="benefit-check" aria-hidden="true">
                <Icon name="check" size={14} />
              </span>
              <p>{t(key)}</p>
            </article>
          ))}
        </div>
      </div>
    </section>
  )
}

export function Testimonials() {
  const { t } = useLanguage()

  return (
    <section className="testimonials-section">
      <div className="wrapper">
        <div className="section-header-row">
          <div className="section-header-text">
            <h2 className="sec-title">{t('test.title')}</h2>
          </div>
          <p className="placeholder-note">{t('test.note')}</p>
        </div>

        <div className="testimonials-grid">
          {testimonials.map((item) => (
            <article className="testimonial-card" key={item.quote}>
              <span className="sample-badge">{t('test.badge')}</span>
              <blockquote>{t(item.quote)}</blockquote>
              <div className="testimonial-author">
                <span className="author-circle" aria-hidden="true">—</span>
                <span className="author-role">{t(item.role)}</span>
              </div>
            </article>
          ))}
        </div>
      </div>
    </section>
  )
}
