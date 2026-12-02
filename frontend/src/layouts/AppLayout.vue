<script setup lang="ts">
import { RouterView, useRoute, useRouter } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import DiaryIcon from '@/components/diary/DiaryIcon.vue'
import '@/assets/diary-theme.css'

const route = useRoute()
const router = useRouter()
const authStore = useAuthStore()

const links = [
  { label: 'Главная', icon: 'home', to: '/dashboard', view: 'today' },
  { label: 'Календарь', icon: 'calendar', to: '/dashboard?view=calendar', view: 'calendar' },
  { label: 'История', icon: 'history', to: '/migraine-attacks', view: 'history' },
  { label: 'Статистика', icon: 'chart', to: '/dashboard?view=statistics', view: 'statistics' },
  { label: 'Давление и пульс', mobileLabel: 'Давление', icon: 'pulse', to: '/vital-measurements', view: 'vitals' },
  { label: 'Препараты', icon: 'pill', to: '/medications', view: 'medications' },
  { label: 'Экспорт', icon: 'download', to: '/data-export', view: 'export' },
  { label: 'Профиль', icon: 'user', to: '/profile', view: 'profile' },
]

function isActive(view: string): boolean {
  if (view === 'history') return route.path.startsWith('/migraine-attacks')
  if (view === 'vitals') return route.path.startsWith('/vital-measurements')
  if (view === 'medications') return route.path === '/medications'
  if (view === 'export') return route.path === '/data-export'
  if (view === 'profile') return route.path === '/profile'
  return route.path === '/dashboard' && (route.query.view ?? 'today') === view
}

async function logout() {
  authStore.signOut()
  await router.replace('/')
}
</script>

<template>
  <div class="md-shell">
    <aside class="md-sidebar">
      <RouterLink to="/dashboard" class="md-brand">
        <DiaryIcon name="brain" :size="33" />
        <span>MigraineDiary<small>Личный дневник здоровья</small></span>
      </RouterLink>

      <nav aria-label="Основная навигация" class="md-nav">
        <RouterLink
          v-for="link in links"
          :key="link.view"
          :to="link.to"
          :class="{ 'md-active': isActive(link.view) }"
          :aria-current="isActive(link.view) ? 'page' : undefined"
        >
          <DiaryIcon :name="link.icon" />
          <span>{{ link.label }}</span>
        </RouterLink>
      </nav>


      <button class="md-logout" type="button" @click="logout">
        <DiaryIcon name="logout" /> Выйти
      </button>
    </aside>

    <div class="md-workspace">
      <header class="md-topbar">
        <RouterLink to="/dashboard" class="md-brand md-mobile-brand">
          <DiaryIcon name="brain" :size="29" /> MigraineDiary
        </RouterLink>
        <span class="md-desktop-label">Личный дневник здоровья</span>
        <RouterLink to="/profile" class="md-account">
          <DiaryIcon name="user" :size="21" />
          <span>{{ authStore.userName }}</span>
        </RouterLink>
        <button
          type="button"
          class="md-mobile-logout"
          aria-label="Выйти"
          @click="logout"
        >
          <DiaryIcon name="logout" :size="21" />
        </button>
      </header>
      <main class="md-content"><RouterView /></main>
    </div>

    <nav class="md-bottom-nav" aria-label="Мобильная навигация">
      <RouterLink
        v-for="link in links"
        :key="link.view"
        :to="link.to"
        :class="{ 'md-active': isActive(link.view) }"
        :aria-current="isActive(link.view) ? 'page' : undefined"
      >
        <DiaryIcon :name="link.icon" :size="23" />
        <span>{{ link.mobileLabel ?? link.label }}</span>
      </RouterLink>
    </nav>
  </div>
</template>
