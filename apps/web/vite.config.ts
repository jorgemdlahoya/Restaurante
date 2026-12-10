import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      // ws: el tablero (017) abre un WebSocket de SignalR por el mismo proxy.
      '/api': { target: 'http://localhost:5000', ws: true },
      '/health': 'http://localhost:5000',
    },
  },
});
