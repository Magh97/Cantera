import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'

// Self-hosted, subset to Latin plus the accents the interface uses (DESIGN-SYSTEM.md 13).
// No CDN: an on-premise install does not depend on the internet.
import '@fontsource/ibm-plex-sans/400.css'
import '@fontsource/ibm-plex-sans/500.css'
import '@fontsource/ibm-plex-sans/600.css'
import '@fontsource/ibm-plex-serif/600.css'
import '@fontsource/ibm-plex-mono/500.css'

import './styles/tokens.css'
import './styles/base.css'
import './styles/app.css'
import App from './App.tsx'

const root = document.getElementById('root')
if (!root) {
  throw new Error('The document has no #root element; index.html is out of sync with main.tsx.')
}

createRoot(root).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
