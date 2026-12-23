import { Footer } from './components/Footer'
import { Header } from './components/Header'
import { useLanguage } from './i18n/LanguageContext'
import { Comunidad } from './sections/Comunidad'
import { Decisiones } from './sections/Decisiones'
import { Hero } from './sections/Hero'
import { Instalacion } from './sections/Instalacion'
import { PorDentro } from './sections/PorDentro'
import { Recorrido } from './sections/Recorrido'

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
        <Recorrido />
        <PorDentro />
        <Decisiones />
        <Instalacion />
        <Comunidad />
      </main>
      <Footer />
    </div>
  )
}
