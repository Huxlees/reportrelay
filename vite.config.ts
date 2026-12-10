import { defineConfig } from 'vite';

export default defineConfig({
  build: {
    outDir: 'server/wwwroot',
    emptyOutDir: true,
    rollupOptions: { input: ['index.html', 'hmis-demo.html'] },
  },
});
