<script setup lang="ts">
import { onBeforeUnmount, ref } from 'vue'
import { register } from '@/api/auth'
import DiaryIcon from '@/components/diary/DiaryIcon.vue'
import '@/assets/public-pages.css'

const name = ref('')
const email = ref('')
const password = ref('')
const confirmPassword = ref('')

const isLoading = ref(false)
const isRegistered = ref(false)
const errorMessage = ref('')

async function handleRegister() {
  if (isLoading.value) return

  errorMessage.value = ''

  if (password.value.length < 8) {
    errorMessage.value = 'Пароль должен содержать минимум 8 символов.'
    return
  }

  if (password.value.length > 128 || confirmPassword.value.length > 128) {
    errorMessage.value = 'Пароль должен содержать не более 128 символов.'
    return
  }

  if (password.value !== confirmPassword.value) {
    errorMessage.value = 'Пароли не совпадают.'
    return
  }

  isLoading.value = true

  try {
    await register({
      name: name.value.trim(),
      email: email.value.trim(),
      password: password.value,
      confirmPassword: confirmPassword.value,
    })

    password.value = ''
    confirmPassword.value = ''
    isRegistered.value = true
  } catch (error) {
    errorMessage.value = error instanceof Error ? error.message : 'Не удалось зарегистрироваться.'
  } finally {
    isLoading.value = false
  }
}
onBeforeUnmount(() => { password.value = ''; confirmPassword.value = '' })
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
        <span class="public-eyebrow"><span class="public-eyebrow-dot"></span> НАЧНИТЕ СЕГОДНЯ</span>
        <h1>Ваш путь к <span>пониманию мигрени</span></h1>
        <p>Соберите историю своих наблюдений: приступы, симптомы, препараты, давление и пульс — в одном дневнике.</p>
        <div class="public-auth-illustration" aria-hidden="true">
          <span class="public-auth-illustration-glow"></span>
          <div class="public-auth-illustration-center"><DiaryIcon name="brain" :size="63" /></div>
          <div class="public-auth-illustration-pill"><DiaryIcon name="pulse" :size="18" /> Самочувствие</div>
          <div class="public-auth-illustration-pill public-auth-pill-right"><DiaryIcon name="chart" :size="18" /> Аналитика</div>
        </div>
      </section>

      <section class="public-auth-card" aria-labelledby="public-register-title">
        <template v-if="isRegistered">
          <span class="public-card-icon"><DiaryIcon name="brain" :size="26" /></span>
          <span class="public-eyebrow">ГОТОВО</span>
          <h2 id="public-register-title">Аккаунт создан!</h2>
          <p class="public-card-description">Регистрация завершена. Теперь вы можете войти в MigraineDiary.</p>
          <RouterLink to="/login" class="public-button public-button-primary public-submit">Перейти ко входу <DiaryIcon name="right" :size="18" /></RouterLink>
        </template>
        <template v-else>
          <span class="public-card-icon"><DiaryIcon name="user" :size="26" /></span>
          <span class="public-eyebrow">РЕГИСТРАЦИЯ</span>
          <h2 id="public-register-title">Создать аккаунт</h2>
          <p class="public-card-description">Зарегистрируйтесь, чтобы начать вести личный дневник мигрени.</p>
          <form class="public-auth-form" @submit.prevent="handleRegister">
            <div class="public-form-group">
              <label for="name">Имя</label>
              <input id="name" v-model.trim="name" type="text" placeholder="Введите имя" autocomplete="name" maxlength="100" required />
            </div>
            <div class="public-form-group">
              <label for="email">Электронная почта</label>
              <input id="email" v-model.trim="email" type="email" placeholder="example@mail.ru" autocomplete="email" maxlength="320" required />
            </div>
            <div class="public-form-group">
              <label for="password">Пароль</label>
              <input id="password" v-model="password" type="password" placeholder="От 8 до 128 символов" autocomplete="new-password" minlength="8" maxlength="128" required />
            </div>
            <div class="public-form-group">
              <label for="confirmPassword">Подтвердите пароль</label>
              <input id="confirmPassword" v-model="confirmPassword" type="password" placeholder="Повторите пароль" autocomplete="new-password" maxlength="128" required />
            </div>
            <p v-if="errorMessage" class="public-error" role="alert">{{ errorMessage }}</p>
            <button type="submit" class="public-button public-button-primary public-submit" :disabled="isLoading">
              {{ isLoading ? 'Регистрация...' : 'Создать аккаунт' }}
              <DiaryIcon v-if="!isLoading" name="right" :size="18" />
            </button>
          </form>
          <p class="public-auth-switch">Уже есть аккаунт? <RouterLink to="/login">Войти</RouterLink></p>
        </template>
      </section>
    </div>
  </main>
</template>
