import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'

// Self-hosted, subset to Latin plus the accents the interface uses (DESIGN-SYSTEM.md 13).
// No CDN: an on-premise install does not depend on the internet.
import '@fontsource/ibm-plex-sans/latin-400.css'
import '@fontsource/ibm-plex-sans/latin-500.css'
import '@fontsource/ibm-plex-sans/latin-600.css'
import '@fontsource/ibm-plex-serif/latin-600.css'
import '@fontsource/ibm-plex-mono/latin-500.css'

import './styles/tokens.css'
import './styles/base.css'
import './styles/app.css'
import App from './App.tsx'
import { PortalApp } from './screens/portal/PortalApp'

const root = document.getElementById('root')
if (!root) {
  throw new Error('The document has no #root element; index.html is out of sync with main.tsx.')
}

// V2-022. The portal is a public surface with its own router and its own token; it never enters the
// resume-or-sign-in logic of the internal application.
const surface = window.location.pathname.startsWith('/portal') ? <PortalApp /> : <App />

createRoot(root).render(<StrictMode>{surface}</StrictMode>)
