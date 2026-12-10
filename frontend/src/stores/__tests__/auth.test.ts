import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useAuthStore } from '../auth'
import { login, getMe, changePassword, deleteAccount } from '@/api/auth'
import { ApiError } from '@/api/http'

vi.mock('@/api/auth', () => ({ login: vi.fn(), getMe: vi.fn(), updateProfile: vi.fn(), changePassword: vi.fn(), deleteAccount: vi.fn() }))
const now = 1700000000000
function seed(expires = now + 1000) {
  sessionStorage.setItem('accessToken', 'old')
  sessionStorage.setItem('expiresAt', new Date(expires).toISOString())
  sessionStorage.setItem('userName', 'Old')
}
const credentials = { email: 'test@example.com', password: 'Password123' }
function response() { return { accessToken: 'new', expiresAt: new Date(now + 5000).toISOString(), userId: '2', name: 'New', email: credentials.email } }
beforeEach(() => {
  vi.useFakeTimers()
  vi.setSystemTime(now)
  const data = new Map<string, string>()
  vi.stubGlobal('sessionStorage', { getItem: (k: string) => data.get(k) ?? null, setItem: (k: string, v: string) => data.set(k, v), removeItem: (k: string) => data.delete(k) })
  setActivePinia(createPinia())
  vi.resetAllMocks()
})
afterEach(() => { vi.clearAllTimers(); vi.useRealTimers(); vi.unstubAllGlobals() })
describe('session security', () => {
  it('restores valid session', () => { seed(); expect(useAuthStore().isAuthenticated).toBe(true) })
  it('clears expired session on startup', () => { seed(now - 1); expect(useAuthStore().accessToken).toBe(''); expect(sessionStorage.getItem('accessToken')).toBeNull() })
  it('expires while idle', () => { seed(); const store = useAuthStore(); vi.advanceTimersByTime(1000); expect(store.isAuthenticated).toBe(false); expect(store.expiryVersion).toBe(1) })
  it('cancels timer on logout', () => { seed(); const store = useAuthStore(); store.signOut(); expect(vi.getTimerCount()).toBe(0) })
  it('replaces old timer on login', async () => { seed(); const store = useAuthStore(); vi.mocked(login).mockResolvedValue(response()); await store.signIn(credentials); vi.advanceTimersByTime(1000); expect(store.accessToken).toBe('new'); vi.advanceTimersByTime(4000); expect(store.accessToken).toBe('') })
  it('checks expiry after clock advances', () => { seed(); const store = useAuthStore(); vi.setSystemTime(now + 2000); store.checkSessionExpiry(); expect(store.accessToken).toBe('') })
  it('ignores stale profile response after logout', async () => { seed(); const store = useAuthStore(); let resolve!: (value: Awaited<ReturnType<typeof getMe>>) => void; vi.mocked(getMe).mockReturnValue(new Promise(r => { resolve = r })); const pending = store.loadCurrentUser(); store.signOut(); resolve({ id: '1', name: 'Old', email: credentials.email, createdAt: new Date(now).toISOString() }); expect(await pending).toBeNull(); expect(store.currentUser).toBeNull() })
  it('clears session after password change', async () => { seed(); const store = useAuthStore(); vi.mocked(changePassword).mockResolvedValue(undefined); expect(await store.replacePassword({ currentPassword: 'old', newPassword: 'new', confirmNewPassword: 'new' })).toBe(true); expect(store.accessToken).toBe('') })
  it('preserves session after rate limit', async () => { seed(); const store = useAuthStore(); vi.mocked(changePassword).mockRejectedValue(new ApiError(429, 'Limited')); await expect(store.replacePassword({ currentPassword: 'old', newPassword: 'new', confirmNewPassword: 'new' })).rejects.toMatchObject({ status: 429 }); expect(store.accessToken).toBe('old') })
  it('keeps expiry timer after failed login', async () => { seed(); const store = useAuthStore(); vi.mocked(login).mockRejectedValue(new Error('Failed')); await expect(store.signIn(credentials)).rejects.toThrow('Failed'); vi.advanceTimersByTime(1000); expect(store.accessToken).toBe('') })
})

describe('account deletion', () => {
  it('clears session after successful deletion', async () => {
    seed()
    const store = useAuthStore()
    vi.mocked(deleteAccount).mockResolvedValue(undefined)
    expect(await store.removeAccount('Password123')).toBe(true)
    expect(deleteAccount).toHaveBeenCalledWith('Password123')
    expect(store.accessToken).toBe('')
    expect(store.currentUser).toBeNull()
    expect(sessionStorage.getItem('accessToken')).toBeNull()
    expect(vi.getTimerCount()).toBe(0)
  })
  it.each([400, 429, 0])('preserves session after error %i', async (status) => {
    seed()
    const store = useAuthStore()
    vi.mocked(deleteAccount).mockRejectedValue(new ApiError(status, 'Failed'))
    await expect(store.removeAccount('wrong')).rejects.toMatchObject({ status })
    expect(store.accessToken).toBe('old')
  })
  it('does not send deletion without a valid session', async () => {
    const store = useAuthStore()
    await expect(store.removeAccount('password')).rejects.toMatchObject({ status: 401 })
    expect(deleteAccount).not.toHaveBeenCalled()
  })
  it('does not clear a newer session after a stale deletion response', async () => {
    seed()
    const store = useAuthStore()
    let resolve!: () => void
    vi.mocked(deleteAccount).mockReturnValue(new Promise<void>(r => { resolve = r }))
    const pending = store.removeAccount('password')
    store.signOut()
    vi.mocked(login).mockResolvedValue(response())
    await store.signIn(credentials)
    resolve()
    expect(await pending).toBe(false)
    expect(store.accessToken).toBe('new')
  })
})
