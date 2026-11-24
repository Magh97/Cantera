import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './styles/base.css'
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
