import { http } from '@/api/http'

export type AutomationScope = 'Household' | 'Account'
export type Edge = 'any' | 'changed' | 'roseTo' | 'fellTo'
export type Comparison = 'lt' | 'lte' | 'gt' | 'gte' | 'eq' | 'neq' | 'contains' | 'notContains' | 'startsWith' | 'isEmpty' | 'inList'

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

export type JarvisFieldType = 'string' | 'number' | 'boolean'

/** automations 2.16: `allowedTools` are the changing tools Jarvis may use; reading ones need no choice. */
export interface JarvisSettings {
  prompt: string
  allowedTools?: string[]
  responseSchema?: Record<string, JarvisFieldType> | null
}

export interface FlowAction {
  /** The block's id in the graph, kept so expressions such as `nodes.then_1.result` stay true. */
  id?: string
  kind: 'mcp_tool' | 'notify' | 'webhook' | 'filter' | 'output' | 'ask_jarvis'
  tool?: string | null
  args?: Record<string, unknown> | null
  notify?: { userIds: string[]; title: string; body: string } | null
  webhook?: { url: string; body?: string | null } | null
  filter?: { list: string; op: 'and' | 'or'; rules: FlowRule[] } | null
  jarvis?: JarvisSettings | null
  output?: { values: Record<string, unknown> } | null
}

export type AutomationKind = 'Automation' | 'Scene'

export type InputType = 'text' | 'number' | 'boolean' | 'choice'

/** automations 2.6: one question a manual run asks; without a default it must be answered. */
export interface ManualInputParam {
  name: string
  type: InputType
  label?: string | null
  default?: string | number | boolean | null
  options?: string[] | null
}

export type ScheduleMode = 'daily' | 'weekly' | 'interval'
export type Weekday = 'mon' | 'tue' | 'wed' | 'thu' | 'fri' | 'sat' | 'sun'

export interface ScheduleSettings {
  mode: ScheduleMode
  time?: string | null
  days?: Weekday[] | null
  everyMinutes?: number | null
}

export interface RunResult {
  runId: string
  status: RunStatus
  outputs: Record<string, unknown>
  steps: RunStep[]
  error?: string | null
}

export interface GraphNode {
  id: string
  type: 'trigger_event' | 'trigger_manual' | 'trigger_schedule' | 'condition' | 'filter' | 'mcp_tool' | 'notify' | 'webhook' | 'output' | 'ask_jarvis' | 'automation_call'
  label?: string | null
  position: { x: number; y: number }
  config: Record<string, unknown>
}

export interface GraphEdge {
  id: string
  from: string
  fromPort: 'out' | 'true' | 'false'
  to: string
}

/** automations 2.39: what an `automation_call` block of a scene holds. */
export interface CallSettings {
  automationId: string
  inputs?: Record<string, unknown> | null
}

/** A manual automation a scene may run. */
export interface CallableAutomation {
  id: string
  name: string
  inputs: ManualInputParam[]
  outputs: string[]
}

/** automations 2.1: a flow as a tree of nodes, run level by level from the trigger. */
export interface AutomationGraph {
  version: 2
  nodes: GraphNode[]
  edges: GraphEdge[]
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
  kind: AutomationKind
  graph: AutomationGraph
  allowMembersToRun: boolean
  allowGuests: boolean
  disabledByFailures: boolean
  lastRunAt: string | null
  lastRunStatus: RunStatus | null
  lastError: string | null
  updatedAt: string
  canRun: boolean
  canEdit: boolean
  /** Fields the flow names that their source no longer describes. */
  warnings?: AutomationWarning[]
}

export interface AutomationWarning {
  nodeId: string
  field: string
  source: string
  sourceVersion: string | null
  /** In a scene: the called automation is gone, or `field` no longer fits its parameters. */
  kind?: 'missing_automation' | 'parameter' | null
}

export type RunStatus = 'Succeeded' | 'Failed' | 'Skipped' | 'Rejected' | 'PartialFailure'

export interface RunStep {
  nodeId: string
  /** `SkippedDryRun`: a step a dry run left out because it would change something (2.35). */
  status: RunStatus | 'SkippedDryRun'
  durationMs: number
  summary?: string | null
  error?: string | null
  /** The run a scene's block started. */
  childRunId?: string | null
  childAutomationId?: string | null
}

export interface AutomationRun {
  id: string
  status: RunStatus
  summary: string | null
  error: string | null
  startedAt: string
  finishedAt: string
  steps: RunStep[]
  triggeredByUserId?: string | null
  triggeredVia?: 'app' | 'jarvis' | 'schedule' | 'scene' | null
  /** The scene's run this one belongs to, and the scene when the person sees it (2.42). */
  parentRunId?: string | null
  parentAutomationId?: string | null
  parentName?: string | null
}

export interface EventField {
  name: string
  title: string
  type: string
  fields?: EventField[] | null
  itemType?: string | null
}

export interface CatalogTrigger {
  scope: AutomationScope
  source: string
  sourceName: string
  eventType: string
  title: string
  deviceId: string | null
  fields: EventField[]
  sourceVersion?: string | null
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
  outputSchema?: Record<string, unknown> | null
  sourceVersion?: string | null
  sampleSchema?: Record<string, unknown> | null
}

export interface AutomationCatalog {
  triggers: CatalogTrigger[]
  actions: CatalogAction[]
  callableAutomations?: CallableAutomation[] | null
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
  graph: AutomationGraph
  kind?: AutomationKind
  allowMembersToRun?: boolean
  allowGuests?: boolean
  confirmActions: boolean
  /** The `updatedAt` the editor was loaded with: a later save is not overwritten (409 `concurrency.conflict`). */
  expectedUpdatedAt?: string
}

export interface DryRun {
  automationId?: string
  householdId: string | null
  scope: AutomationScope
  kind?: AutomationKind
  graph: AutomationGraph
  /** A real event of the trigger to try on. */
  sampleEventId?: string
  /** The parameters of a manual flow, or sample data of an event. */
  inputs?: Record<string, unknown>
}

export interface SampleSchema {
  tool: string
  sourceVersion: string | null
  outputSchema: Record<string, unknown>
}

const base = '/jarvis/api/v1/automations'
const scoped = (householdId: string | null) => (householdId ? { householdId } : {})

export const automationKeys = {
  all: ['automations'] as const,
  list: (householdId: string | null) => ['automations', 'list', householdId] as const,
  catalog: (householdId: string | null, kind: AutomationKind = 'Automation') => ['automations', 'catalog', householdId, kind] as const,
  runs: (id: string) => ['automations', 'runs', id] as const,
  log: (householdId: string | null) => ['automations', 'log', householdId] as const,
}

export const automationsApi = {
  async list(householdId: string | null) {
    return (await http.get<Automation[]>(base, { params: scoped(householdId) })).data
  },
  async catalog(householdId: string | null, kind: AutomationKind = 'Automation') {
    const params = { ...scoped(householdId), kind: kind.toLowerCase() }
    return (await http.get<AutomationCatalog>(`${base}/catalog`, { params })).data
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
  async run(id: string, inputs: Record<string, unknown>) {
    return (await http.post<RunResult>(`${base}/${id}/run`, { inputs }, { timeout: 120_000 })).data
  },
  async dryRun(body: DryRun) {
    return (await http.post<RunResult>(`${base}/dry-run`, body, { timeout: 120_000 })).data
  },
  async sample(householdId: string | null, tool: string, args: Record<string, unknown>) {
    return (await http.post<SampleSchema>(`${base}/catalog/sample`, { householdId, tool, args }, { timeout: 30_000 })).data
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
