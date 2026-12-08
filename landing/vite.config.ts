import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// The landing is a standalone static site; it talks to no API. The demo form reads an optional
// VITE_DEMO_ENDPOINT at build time and simulates success when it is absent.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5174,
  },
  preview: {
    port: 4174,
  },
  build: {
    outDir: 'dist',
    sourcemap: true,
  },
})
