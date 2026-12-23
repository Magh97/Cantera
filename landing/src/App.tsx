import { Footer } from './components/Footer'
import { Header } from './components/Header'
import { useLanguage } from './i18n/LanguageContext'
import { ComoFunciona } from './sections/ComoFunciona'
import { InstalacionComunidad } from './sections/InstalacionComunidad'
import { Limites } from './sections/Limites'
import { Portada } from './sections/Portada'
import { Principios } from './sections/Principios'
import { QueEs } from './sections/QueEs'

export default function App() {
  const { t } = useLanguage()

  return (
    <div id="top">
      <a className="skip-link" href="#contenido">
        {t('skip')}
      </a>
      <Header />
      <main id="contenido">
        <Portada />
        <QueEs />
        <Principios />
        <ComoFunciona />
        <Limites />
        <InstalacionComunidad />
      </main>
      <Footer />
    </div>
  )
}
