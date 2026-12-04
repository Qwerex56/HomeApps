import { http } from '@/api/http'

/** One event of the household/account bus, as JARVIS returns it. A live-only change (`device.state`) has no id. */
export interface BusEvent {
  id?: string
  scope: 'Household' | 'Account'
  householdId: string | null
  userId: string | null
  source: string
  type: string
  summary: string
  visibility: 'Guest' | 'Member' | 'Admin' | 'OwnerOnly'
  isLocation: boolean
  occurredAt: string
  data: Record<string, unknown> | null
}

export interface BusEventsQuery {
  scope?: 'all' | 'account' | 'household'
  householdId?: string
  /** The id of the last event seen. */
  since?: string
  limit?: number
}

export const eventsApi = {
  async list(query: BusEventsQuery = {}) {
    return (await http.get<BusEvent[]>('/jarvis/api/v1/events', { params: query })).data
  },
}
