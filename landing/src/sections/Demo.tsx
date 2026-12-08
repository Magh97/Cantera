import { DemoForm } from '../components/DemoForm'
import { useLanguage } from '../i18n/LanguageContext'
import { Mark } from '../brand/Mark'

export function Demo() {
  const { t } = useLanguage()

  return (
    <section className="demo-band" id="demo">
      <div className="wrapper">
        <div className="demo-grid">
          <div className="demo-left">
            <span className="demo-seal" aria-hidden="true">
              <Mark variant="c" size={26} title={null} color="#FFFFFF" />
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
