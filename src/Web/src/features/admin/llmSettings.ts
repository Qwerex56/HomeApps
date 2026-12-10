import { http } from '@/api/http'

// The model connection of JARVIS (D14). The key goes in and never comes out: the server says only whether one is set.
export interface LlmSettings {
  baseUrl: string
  model: string
  apiKeySet: boolean
  timeoutSeconds: number
  allowScopedModels: boolean
}

/** `apiKey`: absent keeps the stored key, an empty string removes it. */
export interface LlmSettingsInput {
  baseUrl: string
  model: string
  apiKey?: string
  timeoutSeconds: number
  /** Owner only: absent leaves the switch. */
  allowScopedModels?: boolean
}

export interface LlmCheck {
  ok: boolean
  toolsSupported?: boolean
  error: string | null
}

/** automations 2.18: the daily limits of "Ask Jarvis" blocks; only the server Owner changes them. */
export interface AutomationLimits {
  householdDaily: number
  accountDaily: number
  timeoutSeconds: number
  dailyBudgetUsd: number | null
}

export const llmSettingsKeys = {
  settings: ['admin', 'jarvis', 'llm-settings'] as const,
  automationLimits: ['admin', 'jarvis', 'automation-limits'] as const,
}

export const llmSettingsApi = {
  async get() {
    return (await http.get<LlmSettings>('/jarvis/api/v1/admin/llm-settings')).data
  },

  async save(input: LlmSettingsInput) {
    return (await http.put<LlmSettings>('/jarvis/api/v1/admin/llm-settings', input)).data
  },

  async automationLimits() {
    return (await http.get<AutomationLimits>('/jarvis/api/v1/admin/llm-settings/automation-limits')).data
  },

  async saveAutomationLimits(limits: AutomationLimits) {
    return (await http.put<AutomationLimits>('/jarvis/api/v1/admin/llm-settings/automation-limits', limits)).data
  },

  async test() {
    return (await http.post<LlmCheck>('/jarvis/api/v1/admin/llm-settings/test')).data
  },
}
