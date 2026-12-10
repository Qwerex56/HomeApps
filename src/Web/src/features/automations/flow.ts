import type {
  Automation,
  AutomationGraph,
  CatalogAction,
  Comparison,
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

export const COMPARISONS: Comparison[] = ['lt', 'lte', 'gt', 'gte', 'eq', 'neq', 'contains', 'notContains', 'startsWith', 'isEmpty', 'inList']

/** The typed value of a rule; a list written with commas stays text. */
export function ruleValue(cmp: Comparison, text: string) {
  return cmp === 'inList' ? text : parseValue(text)
}

/** The first `prefix_N` no block has yet. */
export function nextId(prefix: string, used: (string | undefined)[]) {
  let n = 1
  while (used.includes(`${prefix}_${n}`)) n++
  return `${prefix}_${n}`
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
  if (action.kind === 'filter') {
    const rules = (action.filter?.rules ?? []).map((r) => `${r.field} ${r.cmp} ${String(r.value)}`).join(', ')
    return `filter: ${action.filter?.list ?? ''} (${rules})`
  }
  if (action.kind === 'output') {
    return `output: ${Object.entries(action.output?.values ?? {}).map(([name, value]) => `${name}=${String(value)}`).join(', ')}`
  }
  if (action.kind === 'ask_jarvis') {
    const tools = (action.jarvis?.allowedTools ?? []).map((name) => catalog.find((c) => c.tool === name)?.title ?? name)
    return [action.jarvis?.prompt ?? '', ...(tools.length ? [`(${tools.join(', ')})`] : [])].join(' ')
  }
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

export function isScheduleComplete(schedule: ScheduleSettings) {
  if (schedule.mode === 'interval') return Number.isInteger(schedule.everyMinutes) && schedule.everyMinutes! >= 5
  return !!schedule.time && (schedule.mode !== 'weekly' || !!schedule.days?.length)
}

export function areInputsComplete(inputs: ManualInputParam[]) {
  const names = inputs.map((i) => i.name.trim())
  return (
    names.every((n) => !!n) &&
    new Set(names).size === names.length &&
    inputs.every((i) => i.type !== 'choice' || (!!i.options?.length && (i.default == null || i.options.includes(String(i.default)))))
  )
}

const COLUMN = 280
const ROW = 120

export function configOf(action: FlowAction): Record<string, unknown> {
  if (action.kind === 'notify') return { ...action.notify }
  if (action.kind === 'webhook') return { ...action.webhook }
  if (action.kind === 'filter') return { ...action.filter }
  if (action.kind === 'output') return { ...action.output }
  if (action.kind === 'ask_jarvis') return { ...action.jarvis }
  const config: Record<string, unknown> = { tool: action.tool }
  if (action.args) config.args = action.args
  return config
}

export function actionOf(node: GraphNode): FlowAction {
  const config = node.config as Record<string, unknown>
  const id = node.id
  if (node.type === 'notify') return { id, kind: 'notify', notify: config as unknown as FlowAction['notify'] }
  if (node.type === 'webhook') return { id, kind: 'webhook', webhook: config as unknown as FlowAction['webhook'] }
  if (node.type === 'filter') return { id, kind: 'filter', filter: config as unknown as FlowAction['filter'] }
  if (node.type === 'output') return { id, kind: 'output', output: config as unknown as FlowAction['output'] }
  if (node.type === 'ask_jarvis') return { id, kind: 'ask_jarvis', jarvis: config as unknown as FlowAction['jarvis'] }
  return { id, kind: 'mcp_tool', tool: config.tool as string, args: (config.args as Record<string, unknown> | undefined) ?? null }
}

/** The blocks whose data (`nodes.<id>`) the expressions of a block read. */
function referencesOf(config: unknown): string[] {
  if (typeof config === 'string') {
    return config.split('{{').slice(1).flatMap((part) => [...part.split('}}')[0]!.matchAll(/\bnodes\.([\w-]+)/g)].map((m) => m[1]!))
  }
  return config && typeof config === 'object' ? Object.values(config).flatMap(referencesOf) : []
}

/**
 * Whom each block of a branch hangs under, when not under the branch's own start: a block reads data only of blocks
 * above it (automations 2.21). Blocks that read nothing stay siblings, so one that fails does not stop another.
 */
function parentsOf(blocks: { id: string; config: unknown }[]) {
  const parents = new Map<string, string>()
  const order = blocks.map((b) => b.id)
  const chainOf = (id: string): string[] => (parents.has(id) ? [...chainOf(parents.get(id)!), id] : [id])
  blocks.forEach((block, i) => {
    const read = referencesOf(block.config).filter((id) => order.indexOf(id) >= 0 && order.indexOf(id) < i)
    // Several blocks read at once must lie on one way down, in the order of the list.
    const chain = [...new Set(read.flatMap(chainOf))].sort((a, b) => order.indexOf(a) - order.indexOf(b))
    chain.slice(1).forEach((id, n) => parents.set(id, chain[n]!))
    if (chain.length) parents.set(block.id, chain[chain.length - 1]!)
  })
  return parents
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
  const used = [...form.actions, ...form.elseActions].map((a) => a.id)
  const branch = (prefix: string, port: GraphEdge['fromPort'], actions: FlowAction[], firstRow: number) => {
    const blocks = actions.map((action) => {
      const id = action.id ?? nextId(prefix, used)
      if (!action.id) used.push(id)
      return { id, type: action.kind, config: configOf(action) }
    })
    const parents = parentsOf(blocks)
    blocks.forEach(({ id, type, config }, i) => {
      nodes.push({ id, type, position: { x: 80 + 2 * COLUMN, y: 80 + (firstRow + i) * ROW }, config })
      const above = parents.get(id)
      edges.push({ id: `e_${id}`, from: above ?? parent, fromPort: above ? 'out' : port, to: id })
    })
  }
  branch('then', form.condition ? 'true' : 'out', form.actions, 0)
  branch('else', 'false', form.elseActions, form.actions.length)
  return { version: 2, nodes, edges }
}

/** The form a graph shows as: its trigger, its first condition, and its actions from the top of the canvas down, split by the way out of a condition. */
export function flowOf(automation: Pick<Automation, 'name' | 'graph'>): FlowForm {
  const { nodes, edges } = automation.graph
  const trigger = nodes.find((n) => n.type.startsWith('trigger_'))
  const condition = nodes.find((n) => n.type === 'condition')
  const otherwise = new Set<string>()
  const then: GraphNode[] = []
  const rest: GraphNode[] = []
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
      if (['notify', 'webhook', 'mcp_tool', 'filter', 'output', 'ask_jarvis'].includes(node.type)) {
        ;(otherwise.has(node.id) ? rest : then).push(node)
      }
    })
    level = next.map((x) => x.node)
  }
  const listed = (blocks: GraphNode[]) => blocks.sort((a, b) => a.position.y - b.position.y).map(actionOf)
  const kind = triggerKindOf(automation)
  const { scope, ...settings } = (trigger?.config ?? {}) as Record<string, unknown>
  return {
    name: automation.name,
    trigger: (kind === 'event' ? (trigger?.config ?? {}) : { scope, source: '', eventType: '' }) as unknown as FlowTrigger,
    ...(kind === 'manual' ? { manual: { inputs: inputsOf(automation) } } : {}),
    ...(kind === 'schedule' ? { schedule: settings as unknown as ScheduleSettings } : {}),
    condition: condition ? (condition.config as unknown as FlowCondition) : null,
    actions: listed(then),
    elseActions: listed(rest),
  }
}

/**
 * Whether the form shows the whole graph. One of another shape (a block below one whose data it does not read, a second condition) would be
 * flattened by a save, so the form does not save it.
 */
export function isFormShaped(automation: Pick<Automation, 'name' | 'graph'>) {
  const { nodes, edges } = automation.graph
  const aliases = new Map<string, string>()
  const trigger = nodes.find((n) => n.type.startsWith('trigger_'))
  const condition = nodes.find((n) => n.type === 'condition')
  if (trigger) aliases.set(trigger.id, 'trigger')
  if (condition) aliases.set(condition.id, 'condition')
  const as = (id: string) => aliases.get(id) ?? id
  const shape = (ids: string[], links: GraphEdge[], name: (id: string) => string) =>
    JSON.stringify([ids.map(name).sort(), links.map((e) => `${name(e.from)}.${e.fromPort}>${name(e.to)}`).sort()])
  const again = graphOf(flowOf(automation))
  return shape(nodes.map((n) => n.id), edges, as) === shape(again.nodes.map((n) => n.id), again.edges, (id) => id)
}

export const JARVIS_FIELD_NAME = /^[A-Za-z][A-Za-z0-9_]{0,39}$/

export function isActionDone(a: FlowAction) {
  if (a.kind === 'ask_jarvis') {
    const names = Object.keys(a.jarvis?.responseSchema ?? {})
    return !!a.jarvis?.prompt.trim() && names.every((name) => JARVIS_FIELD_NAME.test(name))
  }
  return a.kind === 'notify'
      ? !!a.notify?.userIds.length && !!a.notify.title.trim()
      : a.kind === 'webhook'
        ? !!a.webhook?.url.trim()
        : a.kind === 'filter'
          ? !!a.filter?.list.trim() && !!a.filter.rules.length && a.filter.rules.every((r) => !!r.field && (r.cmp === 'isEmpty' || r.value !== ''))
          : a.kind === 'output'
            ? Object.keys(a.output?.values ?? {}).length > 0 && Object.keys(a.output!.values).every((n) => !!n.trim())
            : !!a.tool
}

export function areRulesDone(rules: FlowCondition['rules']) {
  return rules.every((r) => !!r.field && (r.cmp === 'isEmpty' || r.value !== ''))
}

export function isComplete(form: FlowForm) {
  return (
    !!form.name.trim() &&
    (form.manual
      ? areInputsComplete(form.manual.inputs)
      : form.schedule
        ? isScheduleComplete(form.schedule)
        : !!form.trigger.eventType) &&
    form.actions.length > 0 &&
    [...form.actions, ...form.elseActions].every(isActionDone) &&
    (!form.condition || areRulesDone(form.condition.rules))
  )
}
