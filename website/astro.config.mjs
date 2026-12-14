import { defineConfig } from 'astro/config';
import vercel from '@astrojs/vercel';

const productionHost = process.env.VERCEL_PROJECT_PRODUCTION_URL;

export default defineConfig({
  output: 'server',
  adapter: vercel({
    webAnalytics: { enabled: true },
  }),
  devToolbar: { enabled: false },
  site: process.env.SITE_URL || (productionHost ? `https://${productionHost}` : undefined),
});
