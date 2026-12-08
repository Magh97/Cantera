import { FaqList, type FaqEntry } from '../components/FaqList'
import { useLanguage } from '../i18n/LanguageContext'

const faqs: FaqEntry[] = [
  { q: 'faq.q1', a: 'faq.a1' },
  { q: 'faq.q2', a: 'faq.a2' },
  { q: 'faq.q3', a: 'faq.a3' },
  { q: 'faq.q4', a: 'faq.a4' },
  { q: 'faq.q5', a: 'faq.a5' },
  { q: 'faq.q6', a: 'faq.a6' },
  { q: 'faq.q7', a: 'faq.a7' },
  { q: 'faq.q8', a: 'faq.a8' },
]

export function FaqSection() {
  const { t } = useLanguage()

  return (
    <section className="faq-section" id="faq">
      <div className="wrapper">
        <div className="faq-grid">
          <div>
            <h2 className="sec-title">
              {t('faq.title1')}
              <br />
              {t('faq.title2')}
            </h2>
            <p className="sec-desc">{t('faq.desc')}</p>
          </div>
          <FaqList items={faqs} />
        </div>
      </div>
    </section>
  )
}
