import type { ReactNode } from 'react'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'
import { Icon } from '../components/Icon'

function Mock({ children }: { children: ReactNode }) {
  return (
    <div className="mock" aria-hidden="true">
      {children}
    </div>
  )
}

function ChainMock() {
  const { t } = useLanguage()

  return (
    <Mock>
      <div className="mini-chain">
        <div className="mini-node">
          <span className="mini-dot">CJ</span>
          <span className="mock-label">{t('hero.chainReq')}</span>
        </div>
        <span className="mini-line" />
        <div className="mini-node">
          <span className="mini-dot mini-dot--dark">MR</span>
          <span className="mock-label">{t('hero.chainRev')}</span>
        </div>
        <span className="mini-line" />
        <div className="mini-node">
          <span className="mini-dot">DS</span>
          <span className="mock-label">{t('hero.chainApp')}</span>
        </div>
      </div>
    </Mock>
  )
}

function FieldsMock() {
  const { t } = useLanguage()

  return (
    <Mock>
      <div className="mock-title">{t('features.mTitle')}</div>
      <div className="mock-field-grid">
        <div className="mock-field mock-field--full">
          <span className="mock-label">{t('features.mRole')}</span>
          <span className="mock-bar" />
        </div>
        <div className="mock-field">
          <span className="mock-label">{t('features.mDept')}</span>
          <span className="mock-bar" />
        </div>
        <div className="mock-field">
          <span className="mock-label">{t('features.mContract')}</span>
          <span className="mock-chip-soft">{t('features.mFullTime')}</span>
        </div>
        <div className="mock-field">
          <span className="mock-label">{t('features.mOpenings')}</span>
          <span className="mock-chip-soft">2</span>
        </div>
        <div className="mock-field">
          <span className="mock-label">{t('features.mLocation')}</span>
          <span className="mock-bar" />
        </div>
      </div>
    </Mock>
  )
}

function CvMock() {
  const { t } = useLanguage()

  return (
    <Mock>
      <div className="mock-list-row">
        <span className="mock-code">CV-001</span>
        <span className="mock-badge mock-badge--ok">{t('features.mApproved')}</span>
      </div>
      <div className="mock-list-row">
        <span className="mock-code">CV-002</span>
        <span className="mock-badge">{t('features.mReview')}</span>
      </div>
    </Mock>
  )
}

function SurveyMock() {
  return (
    <Mock>
      <div className="mock-title">
        <span className="mock-bar mock-bar--wide" />
      </div>
      <div className="mock-option">
        <span className="mock-check" />
        <span className="mock-bar" />
      </div>
      <div className="mock-option">
        <span className="mock-check mock-check--on" />
        <span className="mock-bar mock-bar--short" />
      </div>
    </Mock>
  )
}

function ScreeningMock() {
  const { t } = useLanguage()

  return (
    <Mock>
      <div className="mock-list-row">
        <span className="mock-label">{t('features.mStatus')}</span>
        <span className="mock-badge mock-badge--ok">{t('features.mApproved')}</span>
      </div>
      <div className="mock-list-row">
        <span className="mock-label">{t('features.mScore')}</span>
        <span className="mock-code">8.5</span>
      </div>
    </Mock>
  )
}

function InterviewMock() {
  const { t } = useLanguage()

  return (
    <Mock>
      <table className="mock-table">
        <thead>
          <tr>
            <th>{t('features.mStage')}</th>
            <th>{t('features.mScore')}</th>
            <th>{t('features.mStatus')}</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td>LP</td>
            <td>8.5</td>
            <td>{t('features.mDone')}</td>
          </tr>
          <tr>
            <td>CR</td>
            <td>7.8</td>
            <td>{t('features.mDone')}</td>
          </tr>
          <tr>
            <td>AT</td>
            <td>—</td>
            <td>{t('features.mScheduled')}</td>
          </tr>
        </tbody>
      </table>
    </Mock>
  )
}

function OfferMock() {
  const { t } = useLanguage()

  return (
    <Mock>
      <div className="mock-timeline">
        <div className="mock-tl"><span className="mock-tl-dot"><Icon name="check" size={8} /></span>{t('features.mOffer1')}</div>
        <div className="mock-tl"><span className="mock-tl-dot"><Icon name="check" size={8} /></span>{t('features.mOffer2')}</div>
        <div className="mock-tl"><span className="mock-tl-dot"><Icon name="check" size={8} /></span>{t('features.mOffer3')}</div>
        <div className="mock-tl mock-tl--muted"><span className="mock-tl-dot mock-tl-dot--muted" />{t('features.mOffer4')}</div>
      </div>
    </Mock>
  )
}

function DocsMock() {
  const { t } = useLanguage()

  return (
    <Mock>
      <div className="mock-title">{t('features.mDocs')}</div>
      <div className="mock-doc"><span>file-01.pdf</span><span className="mock-label">PDF</span></div>
      <div className="mock-doc"><span>file-02.docx</span><span className="mock-label">DOCX</span></div>
      <div className="mock-doc"><span>file-03.pdf</span><span className="mock-label">PDF</span></div>
    </Mock>
  )
}

function PortalMock() {
  const { t } = useLanguage()

  return (
    <Mock>
      <div className="mock-title">{t('features.mPortal')}</div>
      <div className="mock-field">
        <span className="mock-label">{t('features.mEmail')}</span>
        <span className="mock-bar" />
      </div>
      <div className="mock-field mock-field--spaced">
        <span className="mock-label">{t('features.mPassword')}</span>
        <span className="mock-bar mock-bar--short" />
      </div>
      <div className="mock-login">{t('features.mLogin')}</div>
    </Mock>
  )
}

interface Feature {
  title: CopyKey
  body: CopyKey
  mock: ReactNode
}

const features: Feature[] = [
  { title: 'features.f1t', body: 'features.f1d', mock: <ChainMock /> },
  { title: 'features.f2t', body: 'features.f2d', mock: <FieldsMock /> },
  { title: 'features.f3t', body: 'features.f3d', mock: <CvMock /> },
  { title: 'features.f4t', body: 'features.f4d', mock: <SurveyMock /> },
  { title: 'features.f5t', body: 'features.f5d', mock: <ScreeningMock /> },
  { title: 'features.f6t', body: 'features.f6d', mock: <InterviewMock /> },
  { title: 'features.f7t', body: 'features.f7d', mock: <OfferMock /> },
  { title: 'features.f8t', body: 'features.f8d', mock: <DocsMock /> },
  { title: 'features.f9t', body: 'features.f9d', mock: <PortalMock /> },
]

export function Features() {
  const { t } = useLanguage()

  return (
    <section className="features-section" id="funcionalidades">
      <div className="wrapper">
        <div className="section-header-row">
          <div className="section-header-text">
            <h2 className="sec-title">{t('features.title')}</h2>
            <p className="sec-desc">{t('features.desc')}</p>
          </div>
          <div className="pills-row">
            <span className="pill pill--olive">{t('features.pillCompany')}</span>
            <span className="pill">{t('features.pillAgency')}</span>
            <span className="pill">{t('features.pillCandidate')}</span>
          </div>
        </div>

        <div className="features-grid">
          {features.map((feature) => (
            <article className="feature-card" key={feature.title}>
              <h3>{t(feature.title)}</h3>
              <p>{t(feature.body)}</p>
              {feature.mock}
            </article>
          ))}
        </div>
      </div>
    </section>
  )
}

const steps: { eyebrow: CopyKey; title: CopyKey; body: CopyKey; art: ReactNode }[] = [
  {
    eyebrow: 'how.s1e',
    title: 'how.s1t',
    body: 'how.s1d',
    art: <ActivityArt />,
  },
  {
    eyebrow: 'how.s2e',
    title: 'how.s2t',
    body: 'how.s2d',
    art: <CvStackArt />,
  },
  {
    eyebrow: 'how.s3e',
    title: 'how.s3t',
    body: 'how.s3d',
    art: <OfferArt />,
  },
]

function ActivityArt() {
  const { t } = useLanguage()

  return (
    <div className="step-art" aria-hidden="true">
      <div className="step-card">
        <div className="step-card-head">{t('how.activity')}</div>
        <div className="step-row"><span>{t('how.a4')}</span><span>{t('how.justNow')}</span></div>
        <div className="step-row"><span>{t('how.a3')}</span><span>{t('how.justNow')}</span></div>
        <div className="step-row"><span>{t('how.a2')}</span><span>{t('how.justNow')}</span></div>
        <div className="step-row"><span>{t('how.a1')}</span><span>{t('how.justNow')}</span></div>
      </div>
    </div>
  )
}

function CvStackArt() {
  const { t } = useLanguage()

  return (
    <div className="step-art" aria-hidden="true">
      <div className="cv-stack">
        <div className="cv-card"><span>{t('how.cv')}</span><span>14:00</span></div>
        <div className="cv-card"><span>{t('how.cv')}</span><span>14:05</span></div>
        <div className="cv-card"><span>{t('how.cv')}</span><span>14:10</span></div>
      </div>
    </div>
  )
}

function OfferArt() {
  const { t } = useLanguage()

  return (
    <div className="step-art" aria-hidden="true">
      <div className="step-timeline">
        <div className="step-tl"><span className="step-dot" />{t('features.mOffer1')}</div>
        <div className="step-tl"><span className="step-dot" />{t('features.mOffer2')}</div>
        <div className="step-tl step-tl--dim"><span className="step-dot" />{t('features.mOffer3')}</div>
        <div className="step-tl step-tl--dim"><span className="step-dot" />{t('features.mOffer4')}</div>
      </div>
    </div>
  )
}

export function HowItWorks() {
  const { t } = useLanguage()

  return (
    <section className="steps-section" id="como-funciona">
      <div className="wrapper">
        <div className="centered-header">
          <h2 className="sec-title">
            {t('how.title1')}
            <br />
            {t('how.title2')}
          </h2>
          <p className="sec-desc">{t('how.desc')}</p>
        </div>

        <div className="steps-grid">
          {steps.map((step) => (
            <article className="step-panel" key={step.title}>
              {step.art}
              <div>
                <div className="step-eyebrow">{t(step.eyebrow)}</div>
                <h3>{t(step.title)}</h3>
                <p>{t(step.body)}</p>
              </div>
            </article>
          ))}
        </div>
      </div>
    </section>
  )
}
