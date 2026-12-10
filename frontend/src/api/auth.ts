import { apiRequest } from './http'

export interface LoginRequest {
  email: string
  password: string
}

interface LoginResponse {
  accessToken: string
  expiresAt: string
  userId: string
  name: string
  email: string
}

interface RegisterRequest {
  name: string
  email: string
  password: string
  confirmPassword: string
}

interface RegisterResponse {
  id: string
  name: string
  email: string
  createdAt: string
}

export interface MeResponse {
  id: string
  name: string
  email: string
  createdAt: string
}

export interface UpdateProfileRequest {
  name: string
  email: string
}

export interface ChangePasswordRequest {
  currentPassword: string
  newPassword: string
  confirmNewPassword: string
}

export function login(data: LoginRequest) {
  return apiRequest<LoginResponse>('/auth/login', {
    method: 'POST',
    auth: false,
    body: JSON.stringify(data),
  })
}

export function register(data: RegisterRequest) {
  return apiRequest<RegisterResponse>('/auth/register', {
    method: 'POST',
    auth: false,
    body: JSON.stringify(data),
  })
}

export function getMe() {
  return apiRequest<MeResponse>('/auth/me')
}

export function updateProfile(data: UpdateProfileRequest) {
  return apiRequest<MeResponse>('/auth/me', {
    method: 'PUT',
    body: JSON.stringify(data),
  })
}

export function changePassword(data: ChangePasswordRequest) {
  return apiRequest<void>('/auth/change-password', {
    method: 'POST',
    body: JSON.stringify(data),
  })
}

export function deleteAccount(password: string) {
  return apiRequest<void>('/auth/me', {
    method: 'DELETE',
    body: JSON.stringify({ password }),
  })
}
