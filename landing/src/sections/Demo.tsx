import { DemoForm } from '../components/DemoForm'
import { Icon } from '../components/Icon'
import { useLanguage } from '../i18n/LanguageContext'

export function Demo() {
  const { t } = useLanguage()

  return (
    <section className="demo-band" id="demo">
      <div className="wrapper">
        <div className="demo-grid">
          <div className="demo-left">
            <span className="demo-seal" aria-hidden="true">
              <Icon name="logo" size={26} />
            </span>
            <h2>{t('demo.title')}</h2>
            <p>{t('demo.desc')}</p>
          </div>
          <div className="demo-form-card">
            <DemoForm />
          </div>
        </div>
      </div>
    </section>
  )
}
