import { ApiError } from '@/api/http'
import { computed, ref } from 'vue'
import { defineStore } from 'pinia'
import {
  login,
  getMe,
  updateProfile,
  changePassword,
  deleteAccount,
  type LoginRequest,
  type MeResponse,
  type UpdateProfileRequest,
  type ChangePasswordRequest,
} from '@/api/auth'

export const useAuthStore = defineStore('auth', () => {
  const accessToken = ref(sessionStorage.getItem('accessToken') ?? '')
  const userName = ref(sessionStorage.getItem('userName') ?? '')
  const expiresAt = ref(sessionStorage.getItem('expiresAt') ?? '')
  const currentUser = ref<MeResponse | null>(null)
  let sessionVersion = 0
  let profileVersion = 0
  const expiryVersion = ref(0)
  let expiryTimer: ReturnType<typeof setTimeout> | undefined

  function cancelExpiryTimer() {
    if (expiryTimer !== undefined) clearTimeout(expiryTimer)
    expiryTimer = undefined
  }

  function checkSessionExpiry() {
    cancelExpiryTimer()
    if (!hasValidToken()) {
      const hadToken = Boolean(accessToken.value)
      signOut()
      if (hadToken) expiryVersion.value++
      return
    }
    const token = accessToken.value
    expiryTimer = setTimeout(() => {
      if (token !== accessToken.value) return
      checkSessionExpiry()
    }, Math.min(2147483647, Math.max(0, Date.parse(expiresAt.value) - Date.now())))
  }

  function hasValidToken() {
    return (
      Boolean(accessToken.value) &&
      Number.isFinite(Date.parse(expiresAt.value)) &&
      Date.parse(expiresAt.value) > Date.now()
    )
  }

  const isAuthenticated = computed(() => hasValidToken())

  function signOut() {
    cancelExpiryTimer()
    sessionVersion++
    profileVersion++
    accessToken.value = ''
    userName.value = ''
    expiresAt.value = ''
    currentUser.value = null
    sessionStorage.removeItem('accessToken')
    sessionStorage.removeItem('userName')
    sessionStorage.removeItem('expiresAt')
  }

  async function signIn(data: LoginRequest) {
    const version = ++sessionVersion
    const response = await login(data)
    if (version !== sessionVersion) throw new Error('Сессия изменилась. Повторите вход.')
    profileVersion++
    accessToken.value = response.accessToken
    userName.value = response.name
    expiresAt.value = response.expiresAt
    currentUser.value = null
    sessionStorage.setItem('accessToken', response.accessToken)
    sessionStorage.setItem('userName', response.name)
    sessionStorage.setItem('expiresAt', response.expiresAt)
    checkSessionExpiry()
  }

  function applyUser(user: MeResponse) {
    currentUser.value = user
    userName.value = user.name
    sessionStorage.setItem('userName', user.name)
    return user
  }

  async function loadCurrentUser() {
    if (!hasValidToken()) {
      signOut()
      return null
    }
    const session = sessionVersion
    const token = accessToken.value
    const request = ++profileVersion
    try {
      const user = await getMe()
      if (session !== sessionVersion || token !== accessToken.value) return null
      if (request !== profileVersion) return currentUser.value
      return applyUser(user)
    } catch (error) {
      if (error instanceof ApiError && error.status === 401 && session === sessionVersion && token === accessToken.value) {
        signOut()
      }
      throw error
    }
  }

  async function saveProfile(data: UpdateProfileRequest) {
    if (!hasValidToken()) throw new ApiError(401, 'Сессия истекла. Войдите заново.')
    const session = sessionVersion
    const token = accessToken.value
    // Invalidate pending profile reads so they cannot restore old profile values.
    profileVersion++
    const user = await updateProfile(data)
    if (session !== sessionVersion || token !== accessToken.value) return null
    profileVersion++
    return applyUser(user)
  }

  async function replacePassword(data: ChangePasswordRequest): Promise<boolean> {
    if (!hasValidToken()) throw new ApiError(401, 'Сессия истекла. Войдите заново.')
    const session = sessionVersion
    const token = accessToken.value
    await changePassword(data)
    if (session !== sessionVersion || token !== accessToken.value) return false
    // The API revokes existing JWTs. End the current browser session.
    signOut()
    return true
  }

  async function removeAccount(password: string): Promise<boolean> {
    if (!hasValidToken()) throw new ApiError(401, 'Сессия истекла. Войдите заново.')
    const session = sessionVersion
    const token = accessToken.value
    await deleteAccount(password)
    if (session !== sessionVersion || token !== accessToken.value) return false
    signOut()
    return true
  }

  checkSessionExpiry()

  return {
    accessToken,
    userName,
    currentUser,
    isAuthenticated,
    hasValidToken,
    checkSessionExpiry,
    expiryVersion,
    signIn,
    signOut,
    loadCurrentUser,
    saveProfile,
    replacePassword,
    removeAccount,
  }
})
