import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

const api = 'http://localhost:5080';

// In development the API runs separately; proxying keeps everything same-origin (no CORS needed).
export default defineConfig({
  plugins: [react()],
  build: {
    rollupOptions: {
      output: {
        manualChunks: {
          react: ['react', 'react-dom', 'react-router-dom'],
          flow: ['@xyflow/react'],
          signalr: ['@microsoft/signalr'],
        },
      },
    },
  },
  server: {
    port: 5173,
    proxy: {
      '/api': api,
      '/openapi': api,
      '/scalar': api,
      '/hubs': { target: api, ws: true },
    },
  },
});
