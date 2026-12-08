import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'

// Self-hosted, same families as the product (docs/DESIGN-SYSTEM.md). No CDN: an on-premise
// install and a marketing site should not depend on a third-party font host.
import '@fontsource/ibm-plex-sans/400.css'
import '@fontsource/ibm-plex-sans/500.css'
import '@fontsource/ibm-plex-sans/600.css'
import '@fontsource/ibm-plex-sans/700.css'
import '@fontsource/ibm-plex-serif/400.css'
import '@fontsource/ibm-plex-serif/500.css'
import '@fontsource/ibm-plex-serif/600.css'
import '@fontsource/ibm-plex-mono/500.css'

import './styles/tokens.css'
import './styles/base.css'
import './styles/app.css'
import App from './App'
import { BrandPreview } from './brand/BrandPreview'
import { OgPreview } from './brand/OgPreview'
import { LanguageProvider } from './i18n/LanguageContext'

const root = document.getElementById('root')

if (!root) {
  throw new Error('The document has no #root element; index.html is out of sync with main.tsx.')
}

// Dev-only preview routes: /brand for the mark, /og for the social card.
function surfaceFor(path: string) {
  if (!import.meta.env.DEV) {
    return <App />
  }

  if (path.startsWith('/brand')) {
    return <BrandPreview />
  }

  if (path.startsWith('/og/en')) {
    return <OgPreview lang="en" />
  }

  if (path.startsWith('/og')) {
    return <OgPreview />
  }

  return <App />
}

const surface = surfaceFor(window.location.pathname)

createRoot(root).render(
  <StrictMode>
    <LanguageProvider>{surface}</LanguageProvider>
  </StrictMode>,
)
