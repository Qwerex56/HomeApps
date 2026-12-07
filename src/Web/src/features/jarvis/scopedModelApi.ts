import { http } from '@/api/http'

// Own models of a household and of a person (jarvis-model-per-scope). Hand-written until `npm run api:types` is rerun.
// The key goes in and never comes out: the server says only whether one is set.

export type HouseholdModelMode = 'ServerDefault' | 'ExternalProvider' | 'MemberDesktop'
export type AccountModelMode = 'ServerDefault' | 'ExternalProvider' | 'MyDesktop'
export type ConsentStatus = 'None' | 'Pending' | 'Approved' | 'Revoked'

/** Every member gets the first three fields; the rest is filled for the household's admins only. */
export interface HouseholdLlmSettings {
  effectiveMode: 'Server' | 'Household' | 'HouseholdDesktop'
  effectiveModel: string | null
  allowScopedModels: boolean
  mode?: HouseholdModelMode | null
  baseUrl?: string | null
  model?: string | null
  apiKeySet?: boolean
  timeoutSeconds?: number
  onlyHouseholdOrServer?: boolean
  desktopUserId?: string | null
  desktopUserDisplayName?: string | null
  desktopConnected?: boolean
  consentStatus?: ConsentStatus
}

/** `apiKey`: absent keeps the stored key, an empty string removes it. */
export interface SaveHouseholdLlmSettings {
  mode: HouseholdModelMode
  baseUrl: string | null
  model: string | null
  apiKey?: string
  timeoutSeconds: number
  onlyHouseholdOrServer: boolean
  desktopUserId: string | null
}

export interface AccountLlmSettings {
  mode: AccountModelMode
  baseUrl: string | null
  model: string | null
  apiKeySet: boolean
  timeoutSeconds: number
  allowScopedModels: boolean
  desktopConnected: boolean
  desktopModelName: string | null
}

export interface SaveAccountLlmSettings {
  mode: AccountModelMode
  baseUrl: string | null
  model: string | null
  apiKey?: string
  timeoutSeconds: number
}

/** A draft to test; what is left out comes from what is saved. */
export interface TestLlmDraft {
  mode?: string
  baseUrl?: string | null
  model?: string | null
  apiKey?: string
  timeoutSeconds?: number
  desktopUserId?: string | null
}

export interface ScopedLlmCheck {
  ok: boolean
  toolsSupported: boolean
  error: string | null
}

export interface DesktopConsent {
  householdId: string
  status: ConsentStatus
  requestedBy: string | null
  requestedAt: string | null
  decidedAt: string | null
  onlyHouseholdOrServer: boolean
}

export const scopedModelKeys = {
  household: (id: string) => ['jarvis', 'household-llm', id] as const,
  account: ['jarvis', 'account-llm'] as const,
  consents: ['jarvis', 'account-llm', 'consents'] as const,
}

const base = '/jarvis/api/v1'

export const scopedModelApi = {
  async household(id: string) {
    return (await http.get<HouseholdLlmSettings>(`${base}/households/${id}/llm-settings`)).data
  },
  async saveHousehold(id: string, input: SaveHouseholdLlmSettings) {
    return (await http.put<HouseholdLlmSettings>(`${base}/households/${id}/llm-settings`, input)).data
  },
  async testHousehold(id: string, draft?: TestLlmDraft) {
    return (await http.post<ScopedLlmCheck>(`${base}/households/${id}/llm-settings/test`, draft ?? null)).data
  },
  async account() {
    return (await http.get<AccountLlmSettings>(`${base}/account/llm-settings`)).data
  },
  async saveAccount(input: SaveAccountLlmSettings) {
    return (await http.put<AccountLlmSettings>(`${base}/account/llm-settings`, input)).data
  },
  async testAccount(draft?: TestLlmDraft) {
    return (await http.post<ScopedLlmCheck>(`${base}/account/llm-settings/test`, draft ?? null)).data
  },
  async consents() {
    return (await http.get<DesktopConsent[]>(`${base}/account/llm-settings/desktop-consents`)).data
  },
  async decideConsent(householdId: string, approve: boolean) {
    return (
      await http.post<DesktopConsent>(`${base}/account/llm-settings/desktop-consents/${householdId}`, { approve })
    ).data
  },
  async revokeConsent(householdId: string) {
    await http.delete(`${base}/account/llm-settings/desktop-consents/${householdId}`)
  },
}
