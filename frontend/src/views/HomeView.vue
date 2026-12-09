<script setup lang="ts">
import { useAuthStore } from '@/stores/auth'
import DiaryIcon from '@/components/diary/DiaryIcon.vue'
import '@/assets/public-pages.css'

const authStore = useAuthStore()

const features = [
  { icon: 'calendar', number: '01', title: 'Календарь самочувствия', description: 'Видите приступы и измерения в одном календаре.' },
  { icon: 'brain', number: '02', title: 'История приступов', description: 'Записывайте интенсивность боли, симптомы и возможные триггеры.' },
  { icon: 'chart', number: '03', title: 'Наглядная статистика', description: 'Анализируйте частоту, продолжительность и другие показатели.' },
  { icon: 'pulse', number: '04', title: 'Давление и пульс', description: 'Отмечайте измерения и связь с приступами мигрени.' },
  { icon: 'pill', number: '05', title: 'Учёт препаратов', description: 'Сохраняйте принятые препараты и оценивайте их эффект.' },
  { icon: 'download', number: '06', title: 'Экспорт данных', description: 'Выгружайте сохранённые записи из дневника.' },
]
</script>

<template>
  <main class="public-page public-home">
    <div class="public-container">
      <header class="public-header">
        <RouterLink class="public-brand" to="/" aria-label="MigraineDiary — главная">
          <span class="public-brand-symbol"><DiaryIcon name="brain" :size="24" /></span>
          <span>Migraine<span class="public-brand-accent">Diary</span><small>Дневник мигрени</small></span>
        </RouterLink>
        <nav class="public-header-actions" aria-label="Основная навигация">
          <template v-if="authStore.isAuthenticated">
            <span v-if="authStore.userName" class="public-user-name">{{ authStore.userName }}</span>
            <RouterLink to="/dashboard" class="public-button public-button-outline public-button-small">В дневник</RouterLink>
            <button type="button" class="public-text-button" @click="authStore.signOut">Выйти</button>
          </template>
          <template v-else>
            <RouterLink to="/login" class="public-text-button">Войти</RouterLink>
            <RouterLink to="/register" class="public-button public-button-primary public-button-small">Начать вести дневник</RouterLink>
          </template>
        </nav>
      </header>

      <section class="public-hero" aria-labelledby="public-hero-title">
        <div class="public-hero-copy">
          <span class="public-eyebrow"><span class="public-eyebrow-dot"></span> ВАШ ЛИЧНЫЙ ДНЕВНИК</span>
          <h1 id="public-hero-title">Понимайте свою <span>мигрень лучше</span></h1>
          <p>Записывайте приступы, отслеживайте самочувствие и находите закономерности в одном удобном пространстве.</p>
          <div class="public-hero-actions">
            <RouterLink :to="authStore.isAuthenticated ? '/dashboard' : '/register'" class="public-button public-button-primary">
              {{ authStore.isAuthenticated ? 'Открыть дневник' : 'Начать вести дневник' }}
              <DiaryIcon name="right" :size="18" />
            </RouterLink>
            <RouterLink :to="authStore.isAuthenticated ? '/profile' : '/login'" class="public-button public-button-outline">
              {{ authStore.isAuthenticated ? 'Мой профиль' : 'У меня уже есть аккаунт' }}
            </RouterLink>
          </div>
          <span class="public-hero-caption">Ваши записи доступны только в вашей учётной записи.</span>
        </div>

        <div class="public-hero-visual" aria-hidden="true">
          <span class="public-orbit public-orbit-one"></span>
          <span class="public-orbit public-orbit-two"></span>
          <div class="public-visual-center"><DiaryIcon name="brain" :size="66" /></div>
          <div class="public-visual-card public-visual-card-top"><span class="public-visual-icon"><DiaryIcon name="calendar" :size="20" /></span><span>Мой календарь<small>Все записи по дням</small></span></div>
          <div class="public-visual-card public-visual-card-bottom"><span class="public-visual-icon"><DiaryIcon name="chart" :size="20" /></span><span>Анализ приступов<small>Динамика самочувствия</small></span></div>
          <span class="public-visual-spark public-spark-one"></span><span class="public-visual-spark public-spark-two"></span>
        </div>
      </section>

      <section class="public-features" aria-labelledby="public-features-title">
        <div class="public-section-heading"><span class="public-eyebrow">ВОЗМОЖНОСТИ ДНЕВНИКА</span><h2 id="public-features-title">Всё важное — в одном месте</h2><p>Инструменты для ведения записей и анализа самочувствия.</p></div>
        <div class="public-feature-grid">
          <article v-for="feature in features" :key="feature.number" class="public-feature-card">
            <div class="public-feature-top"><span class="public-feature-icon"><DiaryIcon :name="feature.icon" :size="25" /></span><span class="public-feature-number">{{ feature.number }}</span></div>
            <h3>{{ feature.title }}</h3>
            <p>{{ feature.description }}</p>
          </article>
        </div>
      </section>
      <footer class="public-footer"><span>MigraineDiary</span><span>Личный дневник наблюдений за мигренью</span></footer>
    </div>
  </main>
</template>
