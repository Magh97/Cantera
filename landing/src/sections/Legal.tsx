import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

const articles: { id: string; title: CopyKey }[] = [
  { id: 'privacidad', title: 'legal.privacyTitle' },
  { id: 'terminos', title: 'legal.termsTitle' },
  { id: 'transparencia', title: 'legal.transparencyTitle' },
]

/**
 * The legal anchors are real sections, not links to #demo. The text is still a placeholder and
 * says so: a landing that asks for personal data must not link a privacy notice that does not
 * exist, so this section is the honest stand-in until the documents are written.
 */
export function Legal() {
  const { t } = useLanguage()

  return (
    <section className="legal-section" id="legal">
      <div className="wrapper">
        <h2 className="sec-title">{t('legal.title')}</h2>
        <div className="legal-grid">
          {articles.map((article) => (
            <article id={article.id} key={article.id}>
              <h3>{t(article.title)}</h3>
              <p>{t('legal.pending')}</p>
            </article>
          ))}
        </div>
      </div>
    </section>
  )
}
