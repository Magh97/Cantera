import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// The landing is a standalone static site; it talks to no API. The demo form reads an optional
// VITE_DEMO_ENDPOINT at build time and simulates success when it is absent.
export default defineConfig({
  // GitHub Pages serves a project site under /<repo>/; the Pages workflow sets this. Local dev,
  // preview and the Docker image keep the root path.
  base: process.env.VITE_BASE_PATH || '/',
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
