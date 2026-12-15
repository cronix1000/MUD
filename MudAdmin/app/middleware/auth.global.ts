export default defineNuxtRouteMiddleware(async (to) => {
  const auth = useAuth()
  const nuxtApp = useNuxtApp()
  await auth.load(!nuxtApp.isHydrating)
  if (auth.expired.value) return false

  const isLoginPage = to.path === '/login'
  if (!isLoginPage && !auth.user.value) {
    return navigateTo({ path: '/login', query: to.fullPath && to.fullPath !== '/' ? { redirect: to.fullPath } : {} }, { replace: true })
  }
  if (isLoginPage && auth.user.value && !auth.needsSetup.value) {
    return navigateTo(safeRedirectPath(to.query.redirect), { replace: true })
  }
})
