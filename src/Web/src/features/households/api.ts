import { http } from '@/api/http'
import type { components } from '@/api/types/households'

type Schemas = components['schemas']
export type HouseholdRole = NonNullable<Schemas['HouseholdRole']>
export type InviteValidity = NonNullable<Schemas['InviteValidity']>
export type MyHousehold = Schemas['MyHouseholdView']
/** timeZone is the effective zone; timeZoneSource says where it came from (2.11). */
export type Household = Schemas['HouseholdView'] & { timeZone?: string; timeZoneSource?: 'household' | 'owner' | 'fallback' }
export type Member = Schemas['MemberView']
/** 2.9: what a guest may see of the others: name, avatar and role, nothing else. */
export interface MemberName {
  userId: string
  name: string
  avatarUrl: string | null
  role?: HouseholdRole | null
  isActive?: boolean
}
export type MyMembership = Schemas['MyMembershipView']
export type Invite = Schemas['InviteView']
export type InvitePreview = Schemas['InvitePreviewView']
export type AdminHousehold = Schemas['AdminHouseholdView']

/** household-events Q1: the server-wide limit of the households' event bus history. */
export interface HouseholdsServerSettings {
  maxBusEventDays: number
  defaultMaxBusEventDays: number
}

export const VALIDITIES: InviteValidity[] = [
  'ThirtyMinutes',
  'OneHour',
  'SixHours',
  'TwelveHours',
  'OneDay',
  'SevenDays',
]

export const householdKeys = {
  all: ['households'] as const,
  mine: ['households', 'mine'] as const,
  one: (id: string) => ['households', id] as const,
  members: (id: string) => ['households', id, 'members'] as const,
  names: (id: string) => ['households', id, 'names'] as const,
  me: (id: string) => ['households', id, 'me'] as const,
  invites: (id: string) => ['households', id, 'invites'] as const,
  preview: (code: string) => ['households', 'invite', code] as const,
  admin: (q: string) => ['households', 'admin', q] as const,
  serverSettings: ['households', 'server-settings'] as const,
}

/** docs/households.md. Someone who is not a member gets 404, never 403. */
export const householdsApi = {
  async mine() {
    return (await http.get<MyHousehold[]>('/households/v1')).data
  },

  async create(name: string, description: string | null) {
    return (await http.post<{ id: string }>('/households/v1', { name, description })).data.id
  },

  async get(id: string) {
    return (await http.get<Household>(`/households/v1/${id}`)).data
  },

  async update(id: string, name: string, description: string | null) {
    await http.put(`/households/v1/${id}`, { name, description })
  },

  async archive(id: string) {
    await http.post(`/households/v1/${id}/archive`)
  },

  async restore(id: string) {
    await http.post(`/households/v1/${id}/restore`)
  },

  async acknowledgeOwnership(id: string) {
    await http.post(`/households/v1/${id}/ownership/acknowledge`)
  },

  async newGuestLink(id: string) {
    return (await http.post<{ code: string }>(`/households/v1/${id}/guest-link`)).data.code
  },

  async disableGuestLink(id: string) {
    await http.delete(`/households/v1/${id}/guest-link`)
  },

  async members(id: string) {
    return (await http.get<Member[]>(`/households/v1/${id}/members`)).data
  },

  async names(id: string) {
    return (await http.get<MemberName[]>(`/households/v1/${id}/members/names`)).data
  },

  async setTimeZone(id: string, timeZone: string) {
    await http.put(`/households/v1/${id}/timezone`, { timeZone })
  },

  async myMembership(id: string) {
    return (await http.get<MyMembership>(`/households/v1/${id}/members/me`)).data
  },

  async setMyNickname(id: string, nickname: string | null) {
    await http.put(`/households/v1/${id}/members/me/nickname`, { nickname })
  },

  async leave(id: string) {
    await http.delete(`/households/v1/${id}/members/me`)
  },

  async setNickname(id: string, userId: string, nickname: string | null) {
    await http.put(`/households/v1/${id}/members/${userId}/nickname`, { nickname })
  },

  async setRole(id: string, userId: string, role: Exclude<HouseholdRole, 'Owner'>) {
    await http.put(`/households/v1/${id}/members/${userId}/role`, { role })
  },

  async setAccess(id: string, userId: string, until: string | null) {
    await http.put(`/households/v1/${id}/members/${userId}/access`, { until })
  },

  async remove(id: string, userId: string) {
    await http.delete(`/households/v1/${id}/members/${userId}`)
  },

  async transfer(id: string, userId: string) {
    await http.post(`/households/v1/${id}/ownership`, { userId })
  },

  async invites(id: string) {
    return (await http.get<Invite[]>(`/households/v1/${id}/invites`)).data
  },

  async invite(id: string, role: 'Member' | 'Guest', validity: InviteValidity, guestAccessUntil: string | null) {
    await http.post(`/households/v1/${id}/invites`, { role, validity, guestAccessUntil })
  },

  async revokeInvite(id: string, inviteId: string) {
    await http.delete(`/households/v1/${id}/invites/${inviteId}`)
  },

  async preview(code: string) {
    return (await http.get<InvitePreview>(`/invites/v1/${encodeURIComponent(code)}`)).data
  },

  async accept(code: string) {
    return (await http.post<{ id: string }>(`/invites/v1/${encodeURIComponent(code)}/accept`)).data.id
  },

  /** Q7: every household, newest first, 50 at a time; `before` is the last createdAt shown. */
  async all(q: string, before?: string) {
    const params = { ...(q ? { q } : {}), ...(before ? { before } : {}) }
    return (await http.get<AdminHousehold[]>('/admin/households/v1', { params })).data
  },

  async serverSettings() {
    return (await http.get<HouseholdsServerSettings>('/admin/households/v1/settings')).data
  },

  /** The server Owner only. */
  async updateServerSettings(maxBusEventDays: number) {
    return (await http.put<HouseholdsServerSettings>('/admin/households/v1/settings', { maxBusEventDays })).data
  },
}

export const ADMIN_PAGE = 50

const rank: Record<HouseholdRole, number> = { Guest: 0, Member: 1, Admin: 2, Owner: 3 }

/**
 * What my household role lets me do, after docs/households.md. Only for showing the right buttons. A server admin
 * who is not a member (no role) may look at the members (Q7).
 */
export function householdPermissions(myRole: HouseholdRole | null | undefined, serverAdmin = false) {
  const r = myRole ? rank[myRole] : -1
  return {
    seeMembers: r >= rank.Member || (serverAdmin && !myRole),
    member: r >= 0,
    invite: r >= rank.Member,
    edit: r >= rank.Admin,
    guestLink: r >= rank.Admin,
    changeRoles: myRole === 'Owner',
    transfer: myRole === 'Owner',
    archive: myRole === 'Owner',
    leave: r >= 0 && myRole !== 'Owner',
    /** Remove or rename someone below my role. */
    manage: (target: HouseholdRole) => r >= rank.Admin && rank[target] < r,
  }
}

export type HouseholdPermissions = ReturnType<typeof householdPermissions>

/** Codes are shown as ABCDE-FGHJK; case and the dash do not matter to the service. */
export function formatCode(code: string) {
  const plain = code.replace(/[^0-9a-z]/gi, '').toUpperCase()
  return plain.length === 10 ? `${plain.slice(0, 5)}-${plain.slice(5)}` : code.toUpperCase()
}

export function joinUrl(code: string) {
  return `${window.location.origin}/join/${formatCode(code)}`
}
