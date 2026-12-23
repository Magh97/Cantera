import { Icon } from '../components/Icon'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

const ISSUES_URL = 'https://github.com/Magh97/Cantera/issues'
const ONBOARDING_URL = 'https://github.com/Magh97/Cantera/blob/master/ONBOARDING.md'
const ADR_URL = 'https://github.com/Magh97/Cantera/tree/master/docs/adr'
const AUTHOR_URL = 'https://github.com/Magh97'

const participate: { href: string; title: CopyKey; desc: CopyKey }[] = [
  { href: ISSUES_URL, title: 'comunidad.issueT', desc: 'comunidad.issueD' },
  { href: ONBOARDING_URL, title: 'comunidad.onboardingT', desc: 'comunidad.onboardingD' },
  { href: ADR_URL, title: 'comunidad.adrT', desc: 'comunidad.adrD' },
]

const repoMap: { href: string; label: CopyKey; desc: CopyKey }[] = [
  {
    href: 'https://github.com/Magh97/Cantera/blob/master/docs/ROADMAP.md',
    label: 'comunidad.mapRoadmap',
    desc: 'comunidad.mapRoadmapD',
  },
  {
    href: 'https://github.com/Magh97/Cantera/blob/master/docs/V2.md',
    label: 'comunidad.mapV2',
    desc: 'comunidad.mapV2D',
  },
  {
    href: 'https://github.com/Magh97/Cantera/blob/master/CHANGELOG.md',
    label: 'comunidad.mapChangelog',
    desc: 'comunidad.mapChangelogD',
  },
  {
    href: 'https://github.com/Magh97/Cantera/releases',
    label: 'comunidad.mapReleases',
    desc: 'comunidad.mapReleasesD',
  },
  {
    href: ADR_URL,
    label: 'comunidad.mapAdr',
    desc: 'comunidad.mapAdrD',
  },
  {
    href: ONBOARDING_URL,
    label: 'comunidad.mapOnboarding',
    desc: 'comunidad.mapOnboardingD',
  },
  {
    href: 'https://github.com/Magh97/Cantera/blob/master/docs/OPERATIONS.md',
    label: 'comunidad.mapOperations',
    desc: 'comunidad.mapOperationsD',
  },
  {
    href: 'https://github.com/Magh97/Cantera/actions',
    label: 'comunidad.mapActions',
    desc: 'comunidad.mapActionsD',
  },
]

/**
 * How to take part: the maintainer, three entry points and a map of the repository's real
 * documents. Every link points at a file or page that exists in the public repo.
 */
export function Comunidad() {
  const { t } = useLanguage()

  return (
    <section className="community" id="comunidad" aria-labelledby="community-title">
      <div className="wrap">
        <header className="section-head">
          <p className="section-kicker">{t('comunidad.eyebrow')}</p>
          <h2 className="sec-title" id="community-title">
            {t('comunidad.title')}
          </h2>
          <p className="sec-desc">{t('comunidad.lead')}</p>
        </header>

        <div className="community__grid">
          <div className="community__maintainer">
            <p>
              {t('comunidad.maintainer')}{' '}
              <a href={AUTHOR_URL} target="_blank" rel="noopener noreferrer">
                @Magh97 <Icon name="external" size={14} />
              </a>
            </p>

            <ul className="participate">
              {participate.map((item) => (
                <li key={item.href}>
                  <a href={item.href} target="_blank" rel="noopener noreferrer">
                    {t(item.title)} <Icon name="external" size={14} />
                  </a>
                  <p>{t(item.desc)}</p>
                </li>
              ))}
            </ul>
          </div>

          <div className="community__map">
            <h3>{t('comunidad.mapTitle')}</h3>
            <table className="repo-map">
              <caption className="sr-only">{t('comunidad.mapTitle')}</caption>
              <tbody>
                {repoMap.map((row) => (
                  <tr key={row.label}>
                    <th scope="row">
                      <a href={row.href} target="_blank" rel="noopener noreferrer">
                        {t(row.label)} <Icon name="external" size={14} />
                      </a>
                    </th>
                    <td>{t(row.desc)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>

        <p className="community__status">{t('comunidad.status')}</p>
      </div>
    </section>
  )
}
