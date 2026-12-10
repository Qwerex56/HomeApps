import type {
  Automation,
  AutomationGraph,
  CatalogAction,
  FlowAction,
  FlowCondition,
  FlowTrigger,
  GraphEdge,
  GraphNode,
  ManualInputParam,
  ScheduleSettings,
} from './api'

/** How a person's own account is named in an add-on tool's `household` argument. */
export const MY_ACCOUNT = 'my account'

/** What a person typed, as the value it most likely is. */
export function parseValue(text: string): string | number | boolean {
  const trimmed = text.trim()
  if (trimmed === 'true') return true
  if (trimmed === 'false') return false
  const number = Number(trimmed.replace(',', '.'))
  return trimmed !== '' && Number.isFinite(number) ? number : trimmed
}

/** The arguments a tool's own form asks for; the household is chosen apart. */
export function argumentFields(action: CatalogAction | undefined) {
  return Object.entries(action?.inputSchema.properties ?? {}).filter(([name]) => name !== 'household' && name !== 'householdId')
}

/** household-events 2.24: webhooks and tools that ask JARVIS for a confirmation are confirmed when saving. */
export function needsConfirmation(actions: FlowAction[], catalog: CatalogAction[]) {
  return actions.some(
    (a) => a.kind === 'webhook' || (a.kind === 'mcp_tool' && !!catalog.find((c) => c.tool === a.tool)?.needsConfirmation),
  )
}

export function describeAction(action: FlowAction, catalog: CatalogAction[]) {
  if (action.kind === 'webhook') return `webhook: ${action.webhook?.url ?? ''}`
  if (action.kind === 'notify') return `${action.notify?.title ?? ''}`
  const title = catalog.find((c) => c.tool === action.tool)?.title ?? action.tool ?? ''
  const args = Object.entries(action.args ?? {})
    .map(([name, value]) => `${name}=${String(value)}`)
    .join(', ')
  return args ? `${title} (${args})` : title
}

export type AutomationState = 'active' | 'off' | 'failed' | 'pending' | 'rejected'

export function stateOf(a: Automation): AutomationState {
  if (a.approvalStatus === 'Pending') return 'pending'
  if (a.approvalStatus === 'Rejected') return 'rejected'
  if (a.disabledByFailures) return 'failed'
  return a.enabled ? 'active' : 'off'
}

/** The editor's form: the first version's flow, which is the shape a graph of one trigger, one condition and actions below has. */
export interface FlowForm {
  name: string
  trigger: FlowTrigger
  condition: FlowCondition | null
  actions: FlowAction[]
  elseActions: FlowAction[]
  /** Set for a manual flow; of `trigger` only the scope counts then. */
  manual?: { inputs: ManualInputParam[] } | null
  /** Set for a scheduled flow, likewise. */
  schedule?: ScheduleSettings | null
}

export type TriggerKind = 'event' | 'manual' | 'schedule'

export function triggerKindOf(automation: Pick<Automation, 'graph'>): TriggerKind {
  const types = automation.graph.nodes.map((n) => n.type)
  return types.includes('trigger_manual') ? 'manual' : types.includes('trigger_schedule') ? 'schedule' : 'event'
}

/** The parameters a manual automation asks for. */
export function inputsOf(automation: Pick<Automation, 'graph'>): ManualInputParam[] {
  const node = automation.graph.nodes.find((n) => n.type === 'trigger_manual')
  return (node?.config.inputs as ManualInputParam[] | undefined) ?? []
}

function triggerNode(form: Omit<FlowForm, 'name'>): GraphNode {
  const at = { id: 'trigger', position: { x: 80, y: 80 } }
  const scope = form.trigger.scope
  if (form.manual) return { ...at, type: 'trigger_manual', config: { scope, inputs: form.manual.inputs } }
  if (form.schedule) return { ...at, type: 'trigger_schedule', config: { scope, ...form.schedule } }
  return { ...at, type: 'trigger_event', config: { ...form.trigger } }
}

function isScheduleComplete(schedule: ScheduleSettings) {
  if (schedule.mode === 'interval') return Number.isInteger(schedule.everyMinutes) && schedule.everyMinutes! >= 5
  return !!schedule.time && (schedule.mode !== 'weekly' || !!schedule.days?.length)
}

function areInputsComplete(inputs: ManualInputParam[]) {
  const names = inputs.map((i) => i.name.trim())
  return (
    names.every((n) => !!n) &&
    new Set(names).size === names.length &&
    inputs.every((i) => i.type !== 'choice' || (!!i.options?.length && (i.default == null || i.options.includes(String(i.default)))))
  )
}

const COLUMN = 280
const ROW = 120

function configOf(action: FlowAction): Record<string, unknown> {
  if (action.kind === 'notify') return { ...action.notify }
  if (action.kind === 'webhook') return { ...action.webhook }
  const config: Record<string, unknown> = { tool: action.tool }
  if (action.args) config.args = action.args
  return config
}

function actionOf(node: GraphNode): FlowAction {
  const config = node.config as Record<string, unknown>
  if (node.type === 'notify') return { kind: 'notify', notify: config as unknown as FlowAction['notify'] }
  if (node.type === 'webhook') return { kind: 'webhook', webhook: config as unknown as FlowAction['webhook'] }
  return { kind: 'mcp_tool', tool: config.tool as string, args: (config.args as Record<string, unknown> | undefined) ?? null }
}

/** `trigger → condition? → then / else`, with the ids and places the server gives a migrated flow of the first version. */
export function graphOf(form: Omit<FlowForm, 'name'>): AutomationGraph {
  const nodes: GraphNode[] = [triggerNode(form)]
  const edges: GraphEdge[] = []
  let parent = 'trigger'
  if (form.condition) {
    nodes.push({ id: 'condition', type: 'condition', position: { x: 80 + COLUMN, y: 80 }, config: { ...form.condition } })
    edges.push({ id: 'e_condition', from: 'trigger', fromPort: 'out', to: 'condition' })
    parent = 'condition'
  }
  const branch = (prefix: string, port: GraphEdge['fromPort'], actions: FlowAction[], firstRow: number) =>
    actions.forEach((action, i) => {
      const id = `${prefix}_${i + 1}`
      nodes.push({ id, type: action.kind, position: { x: 80 + 2 * COLUMN, y: 80 + (firstRow + i) * ROW }, config: configOf(action) })
      edges.push({ id: `e_${id}`, from: parent, fromPort: port, to: id })
    })
  branch('then', form.condition ? 'true' : 'out', form.actions, 0)
  branch('else', 'false', form.elseActions, form.actions.length)
  return { version: 2, nodes, edges }
}

/** The form a graph shows as: its trigger, its first condition, and its actions in running order, split by the way out of a condition. */
export function flowOf(automation: Pick<Automation, 'name' | 'graph'>): FlowForm {
  const { nodes, edges } = automation.graph
  const trigger = nodes.find((n) => n.type.startsWith('trigger_'))
  const condition = nodes.find((n) => n.type === 'condition')
  const otherwise = new Set<string>()
  const then: FlowAction[] = []
  const rest: FlowAction[] = []
  const seen = new Set<string>(trigger ? [trigger.id] : [])
  let level = trigger ? [trigger] : []
  while (level.length) {
    const next = level
      .flatMap((p) => edges.filter((e) => e.from === p.id).map((e) => ({ edge: e, node: nodes.find((n) => n.id === e.to) })))
      .filter((x): x is { edge: GraphEdge; node: GraphNode } => !!x.node && !seen.has(x.node.id))
      .sort((a, b) => a.node.position.y - b.node.position.y || (a.node.id < b.node.id ? -1 : 1))
    next.forEach(({ edge, node }) => {
      seen.add(node.id)
      if (edge.fromPort === 'false' || otherwise.has(edge.from)) otherwise.add(node.id)
      if (node.type === 'notify' || node.type === 'webhook' || node.type === 'mcp_tool') {
        ;(otherwise.has(node.id) ? rest : then).push(actionOf(node))
      }
    })
    level = next.map((x) => x.node)
  }
  const kind = triggerKindOf(automation)
  const { scope, ...settings } = (trigger?.config ?? {}) as Record<string, unknown>
  return {
    name: automation.name,
    trigger: (kind === 'event' ? (trigger?.config ?? {}) : { scope, source: '', eventType: '' }) as unknown as FlowTrigger,
    ...(kind === 'manual' ? { manual: { inputs: inputsOf(automation) } } : {}),
    ...(kind === 'schedule' ? { schedule: settings as unknown as ScheduleSettings } : {}),
    condition: condition ? (condition.config as unknown as FlowCondition) : null,
    actions: then,
    elseActions: rest,
  }
}

export function isComplete(form: FlowForm) {
  const done = (a: FlowAction) =>
    a.kind === 'notify'
      ? !!a.notify?.userIds.length && !!a.notify.title.trim()
      : a.kind === 'webhook'
        ? !!a.webhook?.url.trim()
        : !!a.tool
  return (
    !!form.name.trim() &&
    (form.manual
      ? areInputsComplete(form.manual.inputs)
      : form.schedule
        ? isScheduleComplete(form.schedule)
        : !!form.trigger.eventType) &&
    form.actions.length > 0 &&
    [...form.actions, ...form.elseActions].every(done) &&
    (!form.condition || form.condition.rules.every((r) => !!r.field && r.value !== ''))
  )
}
