import { Link } from 'react-router'
import { t } from '../i18n/language'

/**
 * A declared absence, not an empty state: the area exists in the shell and the release
 * that fills it is named. No fake controls and no "próximamente" badge, which says nothing.
 */
export function AreaPending({ title, release, children }: { title: string; release: string; children: string }) {
  return (
    <article className="pending">
      <h1>{title}</h1>
      <p className="pending__body">{children}</p>
      <p className="meta">
        {t('Esta área se construye en la release', 'This area is built in release')} {release}.
      </p>
      <Link to="/" className="pending__back">
        {t('Volver a Inicio', 'Back to Home')}
      </Link>
    </article>
  )
}
