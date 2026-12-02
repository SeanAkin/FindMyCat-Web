export interface SessionResponse {
  id: string
  email: string
  displayName: string
  role: UserRole
}

export type AuthProviderName = 'Password' | 'Google'

export interface AuthProvidersResponse {
  providers: AuthProviderName[]
}

export interface PositionAttributes {
  batteryLevel: number | null
  sat: number | null
}

export interface PositionResponse {
  deviceId: number
  fixTime: string
  deviceTime: string
  serverTime: string
  latitude: number
  longitude: number
  altitude: number
  speed: number
  course: number
  accuracy: number
  valid: boolean
  attributes: PositionAttributes
}

export interface NetworkTelemetry {
  status?: string
  mode?: number
  edrx_s?: number
}

export interface CommandTelemetry {
  command?: string
  status?: string
  reason?: string
  method?: string
  satellites?: number
  elapsed_s?: number
  battery?: number
  uptime_s?: number
}

export type DeviceStateEntry = { id: number; receivedAt: string } & Record<string, unknown>

export type DeviceStateResponse = Record<string, DeviceStateEntry>

export interface DeviceEventResponse {
  id: number
  receivedAt: string
  kind: string
  payload: Record<string, unknown>
}

export type DeviceStatus = 'online' | 'offline' | 'unknown'

export interface DeviceResponse {
  id: number
  name: string
  uniqueId: string
  status: DeviceStatus
  lastUpdate: string | null
  disabled: boolean
  position: PositionResponse | null
}

export type DeviceStatusResponse = Omit<DeviceResponse, 'position'>

export type TraccarConnectionErrorCode =
  | 'traccar_not_configured'
  | 'traccar_credential_rejected'
  | 'traccar_unavailable'
  | 'live_updates_disabled'

export interface TraccarConnectionStatusResponse {
  connected: boolean
  code: TraccarConnectionErrorCode | null
}

export interface CredentialStatusResponse {
  traccarConfigured: boolean
  hologramConfigured: boolean
  hologramOrgIdConfigured: boolean
  geolocationConfigured: boolean
  ingestConfigured: boolean
}

export interface IngestKeyResponse {
  apiKey: string
}

export interface AllowedEmailResponse {
  email: string
  addedAt: string
}

export type UserRole = 'User' | 'Administrator'

export interface UserResponse {
  id: string
  email: string
  displayName: string
  role: UserRole
  isPrimaryAdministrator: boolean
  createdAt: string
  lastLoginAt: string
}

export type ApiErrorCode =
  | 'not_allow_listed'
  | 'email_already_registered'
  | 'email_registered_with_password'
  | 'weak_password'
  | 'invalid_credentials'
  | 'primary_administrator_protected'
  | 'allowed_email_not_found'
  | 'user_not_found'
  | 'credential_not_configured'
  | 'invalid_telemetry_payload'
  | 'device_not_found'
  | 'device_position_not_found'
  | 'device_rejected'
  | 'invalid_range'
  | 'range_too_large'
  | 'traccar_not_configured'
  | 'traccar_credential_rejected'
  | 'traccar_unavailable'
  | 'live_updates_disabled'
  | 'hologram_not_configured'
  | 'hologram_device_not_found'
  | 'hologram_credential_rejected'
  | 'hologram_unavailable'
  | 'invalid_device_settings'
  | 'provisioning_not_configured'
