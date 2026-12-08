import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
// Imported from vitest/config (not vite) so the `test` block is type-checked.
import { defineConfig } from 'vitest/config';

// The dev server proxies API traffic so the browser only ever talks to one origin.
// This avoids CORS in development and makes the future authentication cookie behave
// exactly as it will behind Nginx in production.
const apiTarget = 'http://localhost:5080';

export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': { target: apiTarget, changeOrigin: false },
      '/openapi': { target: apiTarget, changeOrigin: false },
      '/health': { target: apiTarget, changeOrigin: false },
      // SignalR notifications: ws enables the WebSocket upgrade.
      '/hubs': { target: apiTarget, changeOrigin: false, ws: true },
    },
  },
  preview: {
    port: 4173,
    strictPort: true,
  },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./src/setupTests.ts'],
    css: false,
    include: ['src/**/*.{test,spec}.{ts,tsx}'],
    exclude: ['e2e/**', 'node_modules/**', 'dist/**'],
    coverage: {
      provider: 'v8',
      reporter: ['text', 'html', 'lcov'],
      include: ['src/**/*.{ts,tsx}'],
      exclude: ['src/**/*.{test,spec}.{ts,tsx}', 'src/setupTests.ts', 'src/vite-env.d.ts'],
    },
  },
});
