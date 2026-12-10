<script setup lang="ts">
import { onBeforeUnmount, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import DiaryIcon from '@/components/diary/DiaryIcon.vue'
import '@/assets/public-pages.css'

const router = useRouter()
const route = useRoute()
const authStore = useAuthStore()

const email = ref('')
const password = ref('')

const isLoading = ref(false)
const errorMessage = ref('')

async function handleLogin() {
  if (isLoading.value) return

  errorMessage.value = ''
  isLoading.value = true

  try {
    await authStore.signIn({
      email: email.value.trim(),
      password: password.value,
    })

    password.value = ''
    const redirect = route.query.redirect
    let destination = '/dashboard'

    if (
      typeof redirect === 'string' &&
      redirect.startsWith('/') &&
      !redirect.startsWith('//') &&
      !redirect.includes('\\')
    ) {
      const target = router.resolve(redirect)
      if (target.matched.length > 0 && target.meta.requiresAuth) {
        destination = target.fullPath
      }
    }

    await router.replace(destination)
  } catch (error) {
    errorMessage.value = error instanceof Error ? error.message : 'Произошла ошибка при входе.'
  } finally {
    isLoading.value = false
  }
}
onBeforeUnmount(() => { password.value = '' })
</script>

<template>
  <main class="public-page public-auth-page">
    <header class="public-auth-header">
      <RouterLink class="public-brand" to="/" aria-label="MigraineDiary — главная">
        <span class="public-brand-symbol"><DiaryIcon name="brain" :size="23" /></span>
        <span>Migraine<span class="public-brand-accent">Diary</span><small>Дневник мигрени</small></span>
      </RouterLink>
      <RouterLink class="public-back-link" to="/"><DiaryIcon name="left" :size="17" /> На главную</RouterLink>
    </header>

    <div class="public-auth-layout">
      <section class="public-auth-intro" aria-label="О дневнике">
        <span class="public-eyebrow"><span class="public-eyebrow-dot"></span> ЛИЧНЫЙ ДНЕВНИК</span>
        <h1>С возвращением <span>в ваш дневник</span></h1>
        <p>Продолжайте отслеживать самочувствие, сохранять наблюдения и анализировать историю приступов.</p>
        <div class="public-auth-illustration" aria-hidden="true">
          <span class="public-auth-illustration-glow"></span>
          <div class="public-auth-illustration-center"><DiaryIcon name="brain" :size="63" /></div>
          <div class="public-auth-illustration-pill"><DiaryIcon name="calendar" :size="18" /> Ваши записи</div>
          <div class="public-auth-illustration-pill public-auth-pill-right"><DiaryIcon name="chart" :size="18" /> Ваша статистика</div>
        </div>
      </section>

      <section class="public-auth-card" aria-labelledby="public-login-title">
        <span class="public-card-icon"><DiaryIcon name="user" :size="26" /></span>
        <span class="public-eyebrow">АВТОРИЗАЦИЯ</span>
        <h2 id="public-login-title">Добро пожаловать!</h2>
        <p class="public-card-description">Войдите в аккаунт, чтобы продолжить работу с дневником мигрени.</p>
        <p v-if="route.query.passwordChanged === '1'" class="public-success-notice" role="status">Пароль изменён. Войдите с новым паролем.</p>
        <form class="public-auth-form" @submit.prevent="handleLogin">
          <div class="public-form-group">
            <label for="email">Электронная почта</label>
            <input id="email" v-model.trim="email" type="email" placeholder="example@mail.ru" autocomplete="username" maxlength="320" required />
          </div>
          <div class="public-form-group">
            <label for="password">Пароль</label>
            <input id="password" v-model="password" type="password" placeholder="Введите пароль" autocomplete="current-password" required />
          </div>
          <p v-if="errorMessage" class="public-error" role="alert">{{ errorMessage }}</p>
          <button type="submit" class="public-button public-button-primary public-submit" :disabled="isLoading">
            {{ isLoading ? 'Выполняется вход...' : 'Войти в дневник' }}
            <DiaryIcon v-if="!isLoading" name="right" :size="18" />
          </button>
        </form>
        <p class="public-auth-switch">Ещё нет аккаунта? <RouterLink to="/register">Зарегистрироваться</RouterLink></p>
      </section>
    </div>
  </main>
</template>
