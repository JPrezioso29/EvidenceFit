import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// Dev server on 5173 (the ASP.NET Core SPA proxy expects this port). Calls to /api go to the API on 5080,
// so the browser sees one origin and no CORS configuration is needed. Same origin also matters for sign-in:
// the session cookie is SameSite=Strict, which works because the browser only ever talks to this one origin.
// EVIDENCEFIT_API overrides the API address (for example to run a second copy beside a Visual Studio session).
declare const process: { env: Record<string, string | undefined> };

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': { target: process.env.EVIDENCEFIT_API ?? 'http://localhost:5080', changeOrigin: false },
    },
  },
});
