import { Footer } from './components/Footer'
import { Header } from './components/Header'
import { TrustBar } from './components/TrustBar'
import { useLanguage } from './i18n/LanguageContext'
import { Audiences } from './sections/Audiences'
import { Demo } from './sections/Demo'
import { FaqSection } from './sections/FaqSection'
import { Hero, Problem, Solution } from './sections/Intro'
import { Legal } from './sections/Legal'
import { Features, HowItWorks } from './sections/Product'
import { ProductShots } from './sections/ProductShots'
import { Impact, Testimonials } from './sections/Proof'
import { Pricing } from './sections/Pricing'
import { Integrations, Security } from './sections/Security'

export default function App() {
  const { t } = useLanguage()

  return (
    <div id="top">
      <a className="skip-link" href="#contenido">
        {t('skip')}
      </a>
      <Header />
      <main id="contenido">
        <Hero />
        <TrustBar />
        <Problem />
        <Solution />
        <Features />
        <HowItWorks />
        <ProductShots />
        <Audiences />
        <Security />
        <Integrations />
        <Impact />
        <Testimonials />
        <Pricing />
        <FaqSection />
        <Demo />
        <Legal />
      </main>
      <Footer />
    </div>
  )
}
