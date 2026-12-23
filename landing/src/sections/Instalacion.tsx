import { useState } from 'react'
import { Icon } from '../components/Icon'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'

const OPERATIONS_URL = 'https://github.com/Magh97/Cantera/blob/master/docs/OPERATIONS.md'

const steps: { title: CopyKey; desc: CopyKey }[] = [
  { title: 'instalacion.step1T', desc: 'instalacion.step1D' },
  { title: 'instalacion.step2T', desc: 'instalacion.step2D' },
  { title: 'instalacion.step3T', desc: 'instalacion.step3D' },
  { title: 'instalacion.step4T', desc: 'instalacion.step4D' },
]

const POWERSHELL = [
  'cd C:\\Cantera',
  '.\\scripts\\install.ps1 -PublishPath C:\\Cantera -CertificatePassword <password> `',
  '  -ConnectionString "Host=localhost;Port=5432;Database=cantera;Username=owner;Password=<owner-password>"',
].join('\n')

const SHELL = [
  'cd /opt/cantera',
  'CANTERA_CERTIFICATE_PASSWORD=<password> bash scripts/install.sh /opt/cantera \\',
  '  "Host=localhost;Port=5432;Database=cantera;Username=owner;Password=<owner-password>"',
].join('\n')

type CopyState = 'idle' | 'copied' | 'error'

const blocks: { id: string; label: CopyKey; code: string }[] = [
  { id: 'powershell', label: 'instalacion.psLabel', code: POWERSHELL },
  { id: 'shell', label: 'instalacion.shLabel', code: SHELL },
]

/**
 * The two real installation commands with a per-block copy button and honest copy states. The
 * scripts are run by the installer; this page only shows the commands.
 */
export function Instalacion() {
  const { t } = useLanguage()
  const [state, setState] = useState<Record<string, CopyState>>({})

  const copy = async (id: string, code: string) => {
    try {
      await navigator.clipboard.writeText(code)
      setState((current) => ({ ...current, [id]: 'copied' }))
    } catch {
      setState((current) => ({ ...current, [id]: 'error' }))
    }
  }

  return (
    <section className="install" id="instalacion" aria-labelledby="install-title">
      <div className="wrap">
        <header className="section-head">
          <p className="section-kicker">{t('instalacion.eyebrow')}</p>
          <h2 className="sec-title" id="install-title">
            {t('instalacion.title')}
          </h2>
          <p className="sec-desc">{t('instalacion.lead')}</p>
        </header>

        <div className="install__grid">
          <div className="install__col">
            <ol className="install__steps">
              {steps.map((step) => (
                <li key={step.title}>
                  <h3>{t(step.title)}</h3>
                  <p>{t(step.desc)}</p>
                </li>
              ))}
            </ol>
            <p className="install__tested">{t('instalacion.tested')}</p>
            <a className="link-arrow" href={OPERATIONS_URL} target="_blank" rel="noopener noreferrer">
              {t('instalacion.docsCta')} <Icon name="external" size={14} />
            </a>
          </div>

          <div className="code-blocks">
            {blocks.map((block) => {
              const current = state[block.id] ?? 'idle'
              const status =
                current === 'copied'
                  ? t('instalacion.copied')
                  : current === 'error'
                    ? t('instalacion.copyError')
                    : ''
              return (
                <div className="code-block" key={block.id}>
                  <div className="code-block__head">
                    <span className="code-block__label">{t(block.label)}</span>
                    <button
                      type="button"
                      className="code-block__copy"
                      onClick={() => copy(block.id, block.code)}
                    >
                      {current === 'copied' ? <Icon name="check" size={14} /> : null}
                      {current === 'copied' ? t('instalacion.copied') : t('instalacion.copy')}
                    </button>
                  </div>
                  <pre>
                    <code>{block.code}</code>
                  </pre>
                  <span
                    className="code-block__status"
                    role="status"
                    aria-live="polite"
                    aria-atomic="true"
                  >
                    {status}
                  </span>
                </div>
              )
            })}
          </div>
        </div>
      </div>
    </section>
  )
}
