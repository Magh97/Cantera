import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// The API is served from the same origin in production: one binary serves the SPA
// and the API (ARCHITECTURE.md section 2). In development the proxy keeps that shape,
// so no request in the client ever needs an absolute host.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: 'http://localhost:5080',
        changeOrigin: false,
      },
    },
  },
  build: {
    outDir: 'dist',
    sourcemap: true,
  },
})
