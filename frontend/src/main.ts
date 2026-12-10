import { createApp, watch } from 'vue'
import { createPinia } from 'pinia'

import App from './App.vue'
import router from './router'

import { setUnauthorizedHandler } from '@/api/http'
import { useAuthStore } from '@/stores/auth'

const app = createApp(App)
const pinia = createPinia()

app.use(pinia)
app.use(router)

setUnauthorizedHandler(() => {
  const authStore = useAuthStore(pinia)

  authStore.signOut()

  const currentRoute = router.currentRoute.value

  if (currentRoute.name === 'login') {
    return
  }

  const redirect = currentRoute.meta.requiresAuth ? currentRoute.fullPath : undefined

  void router.replace({
    name: 'login',
    query: redirect ? { redirect } : {},
  })
})

const authStore = useAuthStore(pinia)
watch(() => authStore.expiryVersion, () => {
  if (authStore.hasValidToken()) return
  const route = router.currentRoute.value
  if (route.meta.requiresAuth) {
    void router.replace({ name: 'login', query: { redirect: route.fullPath } })
  }
})
window.addEventListener('focus', () => authStore.checkSessionExpiry())
document.addEventListener('visibilitychange', () => {
  if (document.visibilityState === 'visible') authStore.checkSessionExpiry()
})

app.mount('#app')
