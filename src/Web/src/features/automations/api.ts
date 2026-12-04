import { http } from '@/api/http'

export type AutomationScope = 'Household' | 'Account'
export type Edge = 'any' | 'changed' | 'roseTo' | 'fellTo'
export type Comparison = 'lt' | 'lte' | 'gt' | 'gte' | 'eq' | 'neq' | 'contains'

export interface FlowTrigger {
  scope: AutomationScope
  source: string
  eventType: string
  deviceId?: string | null
  field?: string | null
  edge?: Edge | null
  timeWindow?: { from: string; to: string } | null
}

export interface FlowRule {
  field: string
  cmp: Comparison
  value: string | number | boolean
}

export interface FlowCondition {
  op: 'and' | 'or'
  rules: FlowRule[]
}

export interface FlowAction {
  kind: 'mcp_tool' | 'notify' | 'webhook'
  tool?: string | null
  args?: Record<string, unknown> | null
  notify?: { userIds: string[]; title: string; body: string } | null
  webhook?: { url: string } | null
}

export interface Automation {
  id: string
  scope: AutomationScope
  householdId: string | null
  authorUserId: string
  effectiveUserId: string
  name: string
  enabled: boolean
  approvalStatus: 'Approved' | 'Pending' | 'Rejected'
  approvalReason: string | null
  trigger: FlowTrigger
  condition: FlowCondition | null
  actions: FlowAction[]
  elseActions: FlowAction[]
  disabledByFailures: boolean
  lastRunAt: string | null
  lastRunStatus: RunStatus | null
  lastError: string | null
  updatedAt: string
}

export type RunStatus = 'Succeeded' | 'Failed' | 'Skipped' | 'Rejected'

export interface AutomationRun {
  id: string
  status: RunStatus
  summary: string | null
  error: string | null
  startedAt: string
  finishedAt: string
}

export interface EventField {
  name: string
  title: string
  type: string
}

export interface CatalogTrigger {
  scope: AutomationScope
  source: string
  sourceName: string
  eventType: string
  title: string
  deviceId: string | null
  fields: EventField[]
}

export interface JsonProperty {
  type?: string
  enum?: unknown[]
  description?: string
}

export interface CatalogAction {
  tool: string
  title: string
  description: string | null
  group: 'device' | 'addon' | 'plugin' | 'core'
  source: string
  inputSchema: { properties?: Record<string, JsonProperty>; required?: string[] }
  readOnly: boolean
  needsConfirmation: boolean
  account: boolean
}

export interface AutomationCatalog {
  triggers: CatalogTrigger[]
  actions: CatalogAction[]
}

export interface ActionLogEntry {
  id: string
  tool: string
  status: string
  readOnly: boolean
  calledAt: string
  userId: string
  householdId: string | null
  arguments: string | null
  result: string | null
  automationId: string | null
  automationName: string | null
}

export interface SaveAutomation {
  scope: AutomationScope
  householdId: string | null
  name: string
  trigger: FlowTrigger
  condition: FlowCondition | null
  actions: FlowAction[]
  elseActions: FlowAction[]
  confirmActions: boolean
}

const base = '/jarvis/api/v1/automations'
const scoped = (householdId: string | null) => (householdId ? { householdId } : {})

export const automationKeys = {
  all: ['automations'] as const,
  list: (householdId: string | null) => ['automations', 'list', householdId] as const,
  catalog: (householdId: string | null) => ['automations', 'catalog', householdId] as const,
  runs: (id: string) => ['automations', 'runs', id] as const,
  log: (householdId: string | null) => ['automations', 'log', householdId] as const,
}

export const automationsApi = {
  async list(householdId: string | null) {
    return (await http.get<Automation[]>(base, { params: scoped(householdId) })).data
  },
  async catalog(householdId: string | null) {
    return (await http.get<AutomationCatalog>(`${base}/catalog`, { params: scoped(householdId) })).data
  },
  async create(body: SaveAutomation) {
    return (await http.post<Automation>(base, body)).data
  },
  async update(id: string, body: SaveAutomation) {
    return (await http.put<Automation>(`${base}/${id}`, body)).data
  },
  async setEnabled(id: string, enabled: boolean) {
    return (await http.patch<Automation>(`${base}/${id}/enabled`, { enabled })).data
  },
  async decide(id: string, approve: boolean, reason: string | null, expectedUpdatedAt: string) {
    return (await http.post<Automation>(`${base}/${id}/decide`, { approve, reason, expectedUpdatedAt })).data
  },
  async remove(id: string) {
    await http.delete(`${base}/${id}`)
  },
  async runs(id: string) {
    return (await http.get<AutomationRun[]>(`${base}/${id}/runs`)).data
  },
  async actionLog(householdId: string | null) {
    return (
      await http.get<ActionLogEntry[]>('/jarvis/api/v1/actions', { params: { ...scoped(householdId), limit: 200 } })
    ).data
  },
}
