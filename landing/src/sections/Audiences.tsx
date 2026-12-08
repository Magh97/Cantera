import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'
import { Icon } from '../components/Icon'

const companyBullets: CopyKey[] = [
  'aud.companyB1',
  'aud.companyB2',
  'aud.companyB3',
  'aud.companyB4',
]

const agencyBullets: CopyKey[] = [
  'aud.agencyB1',
  'aud.agencyB2',
  'aud.agencyB3',
  'aud.agencyB4',
]

export function Audiences() {
  const { t } = useLanguage()

  return (
    <section className="audiences-section" id="audiencias">
      <div className="wrapper">
        <div className="section-header-row">
          <div className="section-header-text">
            <h2 className="sec-title">
              {t('aud.title1')}
              <br />
              {t('aud.title2')}
            </h2>
          </div>
          <div className="pills-row">
            <span className="pill pill--olive">{t('features.pillCompany')}</span>
            <span className="pill">{t('features.pillAgency')}</span>
          </div>
        </div>

        <div className="audiences-grid">
          <article className="audience-card">
            <div className="audience-body">
              <div>
                <h3>{t('aud.companyTitle')}</h3>
                <p className="audience-sub">{t('aud.companySub')}</p>
                <ul className="audience-list">
                  {companyBullets.map((key) => (
                    <li key={key}>
                      <span className="bullet-check" aria-hidden="true"><Icon name="check" size={12} /></span>
                      {t(key)}
                    </li>
                  ))}
                </ul>
              </div>
              <div>
                <a href="#demo" className="btn btn-dark">{t('cta.demo')}</a>
              </div>
            </div>
            <div className="audience-art">
              <div className="aud-dark-card" aria-hidden="true">
                <div className="aud-metric-row"><span>{t('aud.mVacancies')}</span><span className="aud-metric-val">8</span></div>
                <div className="aud-metric-row"><span>{t('aud.mCandidates')}</span><span className="aud-metric-val">42</span></div>
                <div className="aud-metric-row"><span>{t('aud.mInterviews')}</span><span className="aud-metric-val">12</span></div>
              </div>
            </div>
          </article>

          <article className="audience-card audience-card--olive">
            <div className="audience-body">
              <div>
                <h3>{t('aud.agencyTitle')}</h3>
                <p className="audience-sub">{t('aud.agencySub')}</p>
                <ul className="audience-list">
                  {agencyBullets.map((key) => (
                    <li key={key}>
                      <span className="bullet-check" aria-hidden="true"><Icon name="check" size={12} /></span>
                      {t(key)}
                    </li>
                  ))}
                </ul>
              </div>
              <div>
                <a href="#demo" className="btn btn-white">{t('cta.demo')}</a>
              </div>
            </div>
            <div className="audience-art">
              <div className="aud-dark-card" aria-hidden="true">
                <div className="aud-card-head">{t('aud.placements')}</div>
                <div className="aud-metric-row"><span>P-01</span><span className="aud-placed">{t('aud.stPlaced')}</span></div>
                <div className="aud-metric-row"><span>P-02</span><span className="aud-progress">{t('aud.stProgress')}</span></div>
                <div className="aud-metric-row"><span>P-03</span><span className="aud-placed">{t('aud.stPlaced')}</span></div>
                <div className="aud-metric-row"><span>P-04</span><span className="aud-progress">{t('aud.stProgress')}</span></div>
              </div>
            </div>
          </article>
        </div>
      </div>
    </section>
  )
}
