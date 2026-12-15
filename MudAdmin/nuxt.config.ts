export default defineNuxtConfig({
  compatibilityDate: '2025-07-15',
  devtools: { enabled: true },
  devServer: {
    port: 3000,
  },
  modules: ['@nuxtjs/tailwindcss'],
  tailwindcss: { cssPath: '~/Assets/style.css' },
  app: {
    head: {
      title: 'MudAdmin',
      htmlAttrs: { lang: 'en' },
    },
  },
  nitro: {
    routeRules: {
      '/_nuxt/**': {
        headers: {
          'cache-control': 'public, max-age=31536000, immutable'
        }
      }
    }
  }
})
