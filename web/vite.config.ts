/// <reference types="vitest/config" />
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Dev: `npm run dev` on http://localhost:5173, calls go to the API on http://localhost:5102 (start it first).
// Build: `npm run build` writes into the API's wwwroot, so in production the API serves the screens itself.
const api = process.env.EARS_API_URL ?? 'http://localhost:5102'

export default defineConfig({
  plugins: [react()],
  server: { port: 5173, proxy: { '/api': api, '/health': api } },
  build: { outDir: '../src/Ears.Api/wwwroot', emptyOutDir: true },
  test: { environment: 'jsdom', setupFiles: ['./src/test-setup.ts'], include: ['src/**/*.test.{ts,tsx}'] },
})
