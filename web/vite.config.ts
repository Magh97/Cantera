import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// The API is served from the same origin in production: one binary serves the SPA
// and the API (ARCHITECTURE.md section 2). In development the proxy keeps that shape,
// so no request in the client ever needs an absolute host. A machine without the
// development certificate points CANTERA_API_URL at the plain HTTP fallback.
const apiTarget = process.env.CANTERA_API_URL ?? 'https://localhost:7080'

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    // The demo and performance tenants are served by host; their hosts and the loopback alias
    // must reach the same dev server.
    allowedHosts: ['localhost', 'demo.localhost', 'perf.localhost', '127.0.0.1'],
    proxy: {
      '/api': {
        target: apiTarget,
        changeOrigin: false,
        secure: false,
      },
    },
  },
  preview: {
    port: 4173,
    allowedHosts: ['localhost', 'demo.localhost', 'perf.localhost', '127.0.0.1'],
    // `vite preview` serves the built SPA for the end-to-end suite and needs the same
    // proxy, otherwise every call would go to the preview server itself.
    proxy: {
      '/api': {
        target: apiTarget,
        changeOrigin: false,
        secure: false,
      },
    },
  },
  build: {
    outDir: 'dist',
    sourcemap: true,
  },
})
