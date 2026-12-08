import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'
import { Icon, type Glyph } from '../components/Icon'

const security: { icon: Glyph; title: CopyKey; body: CopyKey }[] = [
  { icon: 'lock', title: 'sec.i1t', body: 'sec.i1d' },
  { icon: 'users', title: 'sec.i2t', body: 'sec.i2d' },
  { icon: 'layers', title: 'sec.i3t', body: 'sec.i3d' },
  { icon: 'key', title: 'sec.i4t', body: 'sec.i4d' },
  { icon: 'shield', title: 'sec.i5t', body: 'sec.i5d' },
  { icon: 'userCheck', title: 'sec.i6t', body: 'sec.i6d' },
]

const integrations: { icon: Glyph; title: CopyKey; body: CopyKey }[] = [
  { icon: 'mail', title: 'int.i1t', body: 'int.i1d' },
  { icon: 'inbox', title: 'int.i2t', body: 'int.i2d' },
  { icon: 'key', title: 'int.i3t', body: 'int.i3d' },
  { icon: 'grid', title: 'int.i4t', body: 'int.i4d' },
  { icon: 'database', title: 'int.i5t', body: 'int.i5d' },
  { icon: 'upload', title: 'int.i6t', body: 'int.i6d' },
]

export function Security() {
  const { t } = useLanguage()

  return (
    <section className="security-band" id="seguridad">
      <div className="wrapper">
        <div className="security-head">
          <div>
            <h2 className="sec-title sec-title--light">{t('sec.title')}</h2>
            <p className="sec-desc sec-desc--light">{t('sec.desc')}</p>
          </div>
          <div className="security-count">
            <Icon name="lock" size={20} />
            <span>{t('sec.count')}</span>
          </div>
        </div>

        <div className="security-grid">
          {security.map((item) => (
            <div className="security-cell" key={item.title}>
              <span className="security-icon" aria-hidden="true">
                <Icon name={item.icon} size={26} />
              </span>
              <h3>{t(item.title)}</h3>
              <p>{t(item.body)}</p>
            </div>
          ))}
        </div>
      </div>
    </section>
  )
}

export function Integrations() {
  const { t } = useLanguage()

  return (
    <section className="integrations-section" id="integraciones">
      <div className="wrapper">
        <div className="integrations-grid">
          <div className="integrations-left">
            <h2>{t('int.title')}</h2>
            <p>{t('int.desc')}</p>
            <div className="integrations-list">
              {integrations.map((item) => (
                <div className="integration-item" key={item.title}>
                  <span className="integration-icon" aria-hidden="true">
                    <Icon name={item.icon} size={18} />
                  </span>
                  <div>
                    <h3>{t(item.title)}</h3>
                    <p>{t(item.body)}</p>
                  </div>
                </div>
              ))}
            </div>
          </div>

          <div className="integrations-right">
            <div className="status-card">
              <div className="status-badge">
                <Icon name="check" size={14} />
                <span>{t('int.connected')}</span>
              </div>
              <h3>{t('int.ready')}</h3>
              <p>{t('int.readyDesc')}</p>
              <a href="#demo" className="btn btn-outline">{t('cta.demo')}</a>
            </div>
          </div>
        </div>
      </div>
    </section>
  )
}
