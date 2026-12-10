<script setup lang="ts">
import { computed, onMounted, onBeforeUnmount, ref } from 'vue'
import { useRouter } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import { ApiError } from '@/api/http'
import DiaryIcon from '@/components/diary/DiaryIcon.vue'

const router = useRouter()
const authStore = useAuthStore()
const loading = ref(true)
const loadError = ref('')
const name = ref('')
const email = ref('')
const currentPassword = ref('')
const newPassword = ref('')
const confirmNewPassword = ref('')
const profileError = ref('')
const profileNotice = ref('')
const passwordError = ref('')
const busy = ref<'profile' | 'password' | 'delete' | null>(null)
const deleteDialog = ref<HTMLDialogElement | null>(null)
const deletePassword = ref('')
const deleteError = ref('')
let disposed = false

const user = computed(() => authStore.currentUser)
const initials = computed(() => (user.value?.name.trim().split(/\s+/).slice(0, 2).map(s => Array.from(s)[0] ?? '').join('').toLocaleUpperCase('ru') || 'П'))
const dirty = computed(() => !!user.value && (name.value.trim() !== user.value.name || email.value.trim().toLowerCase() !== user.value.email))
const registeredAt = computed(() => user.value ? new Date(user.value.createdAt).toLocaleDateString('ru-RU') : '—')

function errorText(error: unknown, fallback: string): string {
  if (error instanceof ApiError && error.errors) {
    const details = Object.values(error.errors).flat().filter(Boolean)
    if (details.length) return [...new Set(details)].join(' ')
  }
  return error instanceof Error ? error.message : fallback
}
function resetProfile() {
  name.value = user.value?.name ?? ''
  email.value = user.value?.email ?? ''
  profileError.value = ''
  profileNotice.value = ''
}
function clearPasswords() {
  currentPassword.value = ''
  newPassword.value = ''
  confirmNewPassword.value = ''
}
async function redirectIfExpired(): Promise<boolean> {
  if (authStore.hasValidToken()) return false
  authStore.signOut()
  await router.replace({ name: 'login', query: { redirect: '/profile' } })
  return true
}
async function load() {
  loading.value = true
  loadError.value = ''
  try {
    const result = await authStore.loadCurrentUser()
    if (disposed) return
    if (!result) {
      if (!(await redirectIfExpired())) loadError.value = 'Не удалось получить профиль. Повторите запрос.'
      return
    }
    resetProfile()
  } catch (error) {
    if (!disposed && !(await redirectIfExpired())) loadError.value = errorText(error, 'Не удалось загрузить профиль.')
  } finally {
    if (!disposed) loading.value = false
  }
}
async function save() {
  if (busy.value || !user.value || !dirty.value) return
  profileError.value = ''
  profileNotice.value = ''
  const nextName = name.value.trim()
  const nextEmail = email.value.trim()
  if (!nextName || nextName.length > 100) {
    profileError.value = 'Введите имя длиной от 1 до 100 символов.'
    return
  }
  if (!nextEmail || nextEmail.length > 320 || !/^[^\s@]+@[^\s@]+$/.test(nextEmail)) {
    profileError.value = 'Введите корректный адрес электронной почты.'
    return
  }
  busy.value = 'profile'
  try {
    const updated = await authStore.saveProfile({ name: nextName, email: nextEmail })
    if (!updated || disposed) return
    resetProfile()
    profileNotice.value = 'Изменения сохранены.'
  } catch (error) {
    if (!disposed && !(await redirectIfExpired())) profileError.value = errorText(error, 'Не удалось сохранить профиль.')
  } finally {
    if (!disposed) busy.value = null
  }
}
async function savePassword(event: Event) {
  if (busy.value || !user.value) return
  passwordError.value = ''
  // Read the submitted fields, including values inserted by password managers.
  const form = event.currentTarget
  if (!(form instanceof HTMLFormElement)) return
  const data = new FormData(form)
  currentPassword.value = String(data.get('currentPassword') ?? '')
  newPassword.value = String(data.get('newPassword') ?? '')
  confirmNewPassword.value = String(data.get('confirmNewPassword') ?? '')
  if (!currentPassword.value || newPassword.value.length < 8) {
    passwordError.value = 'Укажите текущий пароль и новый пароль длиной не менее 8 символов.'
    return
  }
  if (newPassword.value.length > 128 || confirmNewPassword.value.length > 128) {
    passwordError.value = 'Новый пароль должен содержать не более 128 символов.'
    return
  }
  if (newPassword.value !== confirmNewPassword.value) {
    passwordError.value = 'Новый пароль и подтверждение не совпадают.'
    return
  }
  if (newPassword.value === currentPassword.value) {
    passwordError.value = 'Новый пароль должен отличаться от текущего.'
    return
  }
  busy.value = 'password'
  try {
    const changed = await authStore.replacePassword({
      currentPassword: currentPassword.value,
      newPassword: newPassword.value,
      confirmNewPassword: confirmNewPassword.value,
    })
    clearPasswords()
    if (changed) await router.replace({ name: 'login', query: { passwordChanged: '1', redirect: '/profile' } })
  } catch (error) {
    if (!disposed && !(await redirectIfExpired())) passwordError.value = errorText(error, 'Не удалось изменить пароль.')
  } finally {
    if (!disposed) busy.value = null
  }
}
function clearDeletion() {
  deletePassword.value = ''
  deleteError.value = ''
}
function openDeletion() {
  if (busy.value || !user.value) return
  clearDeletion()
  deleteDialog.value?.showModal()
}
function closeDeletion() {
  if (busy.value === 'delete') return
  deleteDialog.value?.close()
  clearDeletion()
}
async function confirmDeletion(event: Event) {
  if (busy.value || !user.value) return
  const form = event.currentTarget
  if (!(form instanceof HTMLFormElement)) return
  const password = String(new FormData(form).get('deletePassword') ?? '')
  if (!password) return
  deleteError.value = ''
  busy.value = 'delete'
  try {
    const deleted = await authStore.removeAccount(password)
    clearDeletion()
    clearPasswords()
    deleteDialog.value?.close()
    if (deleted && !disposed) await router.replace('/')
  } catch (error) {
    deletePassword.value = ''
    if (!disposed && !(await redirectIfExpired())) {
      deleteError.value = errorText(error, 'Не удалось удалить аккаунт.')
    }
  } finally {
    if (!disposed) busy.value = null
  }
}
async function logout() {
  clearPasswords()
  authStore.signOut()
  await router.replace('/')
}
onMounted(() => { void load() })
onBeforeUnmount(() => { disposed = true; clearPasswords(); clearDeletion(); deleteDialog.value?.close() })
</script>

<template>
  <div class="profile-page">
    <header class="hero">
      <div>
        <p class="eyebrow">ЛИЧНЫЙ ДНЕВНИК</p>
        <h1>Мой профиль</h1>
        <p class="muted">Управляйте личными данными и безопасностью аккаунта.</p>
      </div>
      <div class="hero-icon" aria-hidden="true"><DiaryIcon name="user" :size="52" /></div>
    </header>
    <p v-if="loading" class="panel muted" role="status">Загружаем профиль…</p>
    <section v-else-if="loadError" class="panel" role="alert">
      <p class="error">{{ loadError }}</p>
      <button class="secondary" type="button" @click="load">Повторить</button>
    </section>
    <template v-else-if="user">
      <section class="panel identity" aria-label="Учётная запись">
        <div class="avatar" aria-hidden="true">{{ initials }}</div>
        <div class="identity-text">
          <h2>{{ user.name }}</h2>
          <p class="muted">{{ user.email }}</p>
          <p class="small muted">Дата регистрации: {{ registeredAt }}</p>
        </div>
      </section>
      <section class="panel" aria-labelledby="personal-title">
        <h2 id="personal-title">Личные данные</h2>
        <p class="muted small">После изменения электронной почты используйте новый адрес для входа.</p>
        <form class="form" @submit.prevent="save">
          <div class="fields">
            <label for="profile-name">Имя<input id="profile-name" v-model="name" type="text" autocomplete="name" required maxlength="100" :disabled="!!busy" /></label>
            <label for="profile-email">Электронная почта<input id="profile-email" v-model="email" type="email" autocomplete="email" required maxlength="320" :disabled="!!busy" /></label>
          </div>
          <p v-if="profileError" class="error" role="alert">{{ profileError }}</p>
          <p v-if="profileNotice" class="notice" role="status">{{ profileNotice }}</p>
          <div class="actions">
            <button type="submit" class="primary" :disabled="!!busy || !dirty">{{ busy === 'profile' ? 'Сохраняем…' : 'Сохранить изменения' }}</button>
            <button type="button" class="secondary" :disabled="!!busy || !dirty" @click="resetProfile">Отмена</button>
          </div>
        </form>
      </section>
      <section class="panel" aria-labelledby="password-title">
        <h2 id="password-title">Изменение пароля</h2>
        <p class="muted small">Новый пароль должен содержать от 8 до 128 символов. После изменения потребуется заново войти в аккаунт.</p>
        <form class="form password-form" @submit.prevent="savePassword">
          <label for="profile-current-password">Текущий пароль<input id="profile-current-password" name="currentPassword" v-model="currentPassword" type="password" autocomplete="current-password" required :disabled="!!busy" /></label>
          <div class="fields">
            <label for="profile-new-password">Новый пароль<input id="profile-new-password" name="newPassword" v-model="newPassword" type="password" autocomplete="new-password" minlength="8" maxlength="128" required :disabled="!!busy" /></label>
            <label for="profile-confirm-password">Подтверждение нового пароля<input id="profile-confirm-password" name="confirmNewPassword" v-model="confirmNewPassword" type="password" autocomplete="new-password" minlength="8" maxlength="128" required :disabled="!!busy" /></label>
          </div>
          <p v-if="passwordError" class="error" role="alert">{{ passwordError }}</p>
          <div class="actions"><button class="primary" type="submit" :disabled="!!busy">{{ busy === 'password' ? 'Изменяем…' : 'Изменить пароль' }}</button></div>
        </form>
      </section>
      <section class="panel session-panel" aria-labelledby="session-title">
        <div><h2 id="session-title">Текущая сессия</h2><p class="muted small">Выход из аккаунта на этом устройстве.</p></div>
        <button type="button" class="secondary" :disabled="!!busy" @click="logout"><DiaryIcon name="logout" :size="19" /> Выйти из аккаунта</button>
      </section>
      <section class="panel session-panel" aria-labelledby="delete-title">
        <div><h2 id="delete-title">Удаление аккаунта</h2><p class="muted small">Безвозвратное удаление учётной записи и всех данных дневника.</p></div>
        <button type="button" class="secondary danger-outline" :disabled="!!busy" @click="openDeletion">Удалить аккаунт</button>
      </section>
    </template>
    <dialog ref="deleteDialog" class="delete-dialog" aria-labelledby="delete-dialog-title" aria-describedby="delete-warning" @cancel.prevent="closeDeletion" @close="clearDeletion">
      <h2 id="delete-dialog-title">Удалить аккаунт?</h2>
      <p id="delete-warning" class="muted">Это действие необратимо. Все записи о приступах, препараты, измерения давления и пульса будут удалены.</p>
      <form class="form" @submit.prevent="confirmDeletion">
        <label for="delete-password">Текущий пароль<input id="delete-password" name="deletePassword" v-model="deletePassword" type="password" autocomplete="current-password" required :disabled="!!busy" /></label>
        <p v-if="deleteError" class="error" role="alert">{{ deleteError }}</p>
        <div class="actions">
          <button type="button" class="secondary" autofocus :disabled="!!busy" @click="closeDeletion">Отмена</button>
          <button type="submit" class="primary danger-solid" :disabled="!!busy">{{ busy === 'delete' ? 'Удаляем…' : 'Удалить навсегда' }}</button>
        </div>
      </form>
    </dialog>
  </div>
</template>

<style scoped>
.profile-page { display: grid; gap: 18px; max-width: 1100px; margin: auto; min-width: 0; }
.hero { display: flex; align-items: center; justify-content: space-between; gap: 24px; padding: clamp(24px, 4vw, 42px); background: linear-gradient(115deg, #f3e7fb, #fbf7fe 65%, #f9f0fe); border: 1px solid var(--md-border); border-radius: 28px; }
.hero h1 { margin: 8px 0; color: var(--md-dark); font-size: clamp(28px, 4vw, 42px); letter-spacing: -1px; }
.eyebrow { color: var(--md-primary); font-size: 11px; font-weight: 800; letter-spacing: 1.5px; margin: 0; }
.hero-icon { display: grid; place-items: center; flex-shrink: 0; width: 110px; height: 110px; background: #e9d8f6; color: var(--md-primary); border-radius: 50%; }
.panel { min-width: 0; padding: 24px; background: var(--md-card); border: 1px solid var(--md-border); border-radius: 24px; box-shadow: 0 5px 20px #4b2c7010; }
h2 { font-size: 19px; margin: 0 0 8px; color: var(--md-dark); overflow-wrap: anywhere; }
.muted { color: var(--md-muted); margin: 5px 0; overflow-wrap: anywhere; }
.small { font-size: 13px; }
.identity { display: flex; align-items: center; gap: 16px; }
.identity-text { min-width: 0; }
.avatar { display: grid; place-items: center; flex-shrink: 0; width: 64px; height: 64px; border-radius: 20px; color: var(--md-primary); background: var(--md-soft); font-size: 24px; font-weight: 700; }
.form { display: grid; gap: 16px; margin-top: 20px; }
.fields { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 16px; }
.form label { display: grid; gap: 7px; color: var(--md-muted); font-size: 13px; min-width: 0; }
.form input { width: 100%; box-sizing: border-box; min-height: 44px; padding: 10px 12px; border: 1px solid var(--md-border); border-radius: 12px; background: var(--md-card); color: var(--md-dark); }
.password-form > label { max-width: 480px; }
.actions { display: flex; flex-wrap: wrap; gap: 10px; align-items: center; }
.primary, .secondary { display: inline-flex; align-items: center; justify-content: center; gap: 7px; padding: 11px 17px; border-radius: 12px; font-size: 13px; font-weight: 700; }
.primary { background: linear-gradient(100deg, #9c70cd, #7548ad); color: white; border: 1px solid transparent; }
.secondary { background: var(--md-card); border: 1px solid var(--md-border); color: var(--md-primary); }
.secondary:hover:not(:disabled) { background: var(--md-soft); }
.session-panel { display: flex; flex-wrap: wrap; gap: 12px; align-items: center; justify-content: space-between; }
.error, .notice { margin: 0; padding: 12px 15px; border-radius: 12px; overflow-wrap: anywhere; }
.error { background: #fce9ed; color: #892b46; }
.notice { background: var(--md-soft); color: var(--md-primary); }
@media (max-width: 600px) { .hero { padding: 22px; } .hero-icon { display: none; } .panel { padding: 16px; } .fields { grid-template-columns: 1fr; } }
.danger-outline { color: #a33550; border-color: #d7a0ad; }
.danger-outline:hover:not(:disabled) { background: #fce9ed; }
.danger-solid { background: #a33550; }
.delete-dialog { box-sizing: border-box; width: min(460px, calc(100% - 32px)); max-height: calc(100% - 32px); overflow: auto; margin: auto; padding: 24px; border: 1px solid var(--md-border); border-radius: 24px; background: var(--md-card); color: var(--md-dark); box-shadow: 0 16px 60px #30204040; }
.delete-dialog::backdrop { background: #241a3666; }
</style>
