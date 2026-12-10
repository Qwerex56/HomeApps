import type { AutomationCatalog, AutomationGraph, FlowAction, FlowCondition, GraphEdge, GraphNode, ManualInputParam, ScheduleSettings } from './api'
import { actionOf, areInputsComplete, areRulesDone, graphOf, isActionDone, isScheduleComplete, nextId, ruleValue } from './flow'

// automations 2.1, 2.2: what the canvas and the card list do to a graph. Every change gives a new graph.

export type Port = GraphEdge['fromPort']
export type StepType = 'condition' | 'filter' | 'mcp_tool' | 'notify' | 'webhook' | 'output' | 'ask_jarvis' | 'automation_call'

export const FLOW_TYPES: StepType[] = ['condition', 'filter']
export const ACTION_TYPES: StepType[] = ['mcp_tool', 'ask_jarvis', 'notify', 'webhook', 'output']
export const SCENE_TYPES: StepType[] = ['automation_call']
export const MAX_NODES = 30

const COLUMN = 280
const ROW = 120

export const isTrigger = (node: Pick<GraphNode, 'type'>) => node.type.startsWith('trigger_')
export const triggerOf = (graph: AutomationGraph) => graph.nodes.find(isTrigger)
export const triggersOf = (graph: AutomationGraph) => graph.nodes.filter(isTrigger)
/** The trigger a block hangs under: a scene may have several. */
export const rootOf = (graph: AutomationGraph, id: string) => {
  const top = ancestorsOf(graph, id)[0] ?? graph.nodes.find((n) => n.id === id)
  return top && isTrigger(top) ? top : triggerOf(graph)
}
export const groupOf = (type: GraphNode['type']) =>
  type.startsWith('trigger_') ? 'trigger' : type === 'condition' || type === 'filter' ? 'flow' : 'action'

/** A flow to start from: an event and a notification to oneself. */
export function emptyGraph(scope: 'Household' | 'Account', me: string): AutomationGraph {
  return graphOf({
    trigger: { scope, source: '', eventType: '' },
    condition: null,
    actions: [{ id: 'then_1', kind: 'notify', notify: { userIds: [me], title: '', body: '' } }],
    elseActions: [],
  })
}

/** A scene to start from: a button and one automation to run. */
export function emptyScene(scope: 'Household' | 'Account'): AutomationGraph {
  return {
    version: 2,
    nodes: [
      { id: 'trigger', type: 'trigger_manual', position: { x: 80, y: 80 }, config: { scope, inputs: [] } },
      { id: 'call_1', type: 'automation_call', position: { x: 80 + COLUMN, y: 80 }, config: { automationId: '', inputs: {} } },
    ],
    edges: [{ id: 'e_call_1', from: 'trigger', fromPort: 'out', to: 'call_1' }],
  }
}

export function triggerConfig(type: GraphNode['type'], scope: 'Household' | 'Account'): Record<string, unknown> {
  if (type === 'trigger_manual') return { scope, inputs: [] }
  if (type === 'trigger_schedule') return { scope, mode: 'daily', time: '08:00' }
  return { scope, source: '', eventType: '' }
}

/** Another way to start a scene, with a branch of its own. */
export function addTrigger(graph: AutomationGraph, type: GraphNode['type'], scope: 'Household' | 'Account') {
  const id = nextId('trigger', graph.nodes.map((n) => n.id))
  const position = { x: 80, y: Math.max(...graph.nodes.map((n) => n.position.y)) + ROW }
  return { graph: { ...graph, nodes: [...graph.nodes, { id, type, position, config: triggerConfig(type, scope) }] }, id }
}

function newConfig(type: StepType, me: string): Record<string, unknown> {
  if (type === 'automation_call') return { automationId: '', inputs: {} }
  if (type === 'condition') return { op: 'and', rules: [{ field: '', cmp: 'eq', value: '' }] }
  if (type === 'filter') return { list: '', op: 'and', rules: [{ field: '', cmp: 'eq', value: '' }] }
  if (type === 'notify') return { userIds: [me], title: '', body: '' }
  if (type === 'webhook') return { url: '' }
  if (type === 'output') return { values: {} }
  if (type === 'ask_jarvis') return { prompt: '', allowedTools: [] }
  return { tool: '', args: {} }
}

export function childrenOf(graph: AutomationGraph, id: string, port?: Port): GraphNode[] {
  return graph.edges
    .filter((e) => e.from === id && (!port || e.fromPort === port))
    .flatMap((e) => graph.nodes.filter((n) => n.id === e.to))
    .sort((a, b) => a.position.y - b.position.y || (a.id < b.id ? -1 : 1))
}

/** The way into a new step below `parent`: a condition has two, an output none. */
export function portsOf(node: GraphNode): Port[] {
  if (node.type === 'output') return []
  return node.type === 'condition' ? ['true', 'false'] : ['out']
}

export function addNode(graph: AutomationGraph, parentId: string, port: Port, type: StepType, me: string) {
  const parent = graph.nodes.find((n) => n.id === parentId)!
  const prefix = type === 'mcp_tool' ? 'tool' : type === 'automation_call' ? 'call' : type
  const id = nextId(prefix, graph.nodes.map((n) => n.id))
  const position = { x: parent.position.x + COLUMN, y: parent.position.y + (port === 'false' ? ROW : 0) }
  while (graph.nodes.some((n) => Math.abs(n.position.x - position.x) < COLUMN / 2 && Math.abs(n.position.y - position.y) < ROW)) {
    position.y += ROW
  }
  const node: GraphNode = { id, type, position, config: newConfig(type, me) }
  const edge: GraphEdge = { id: `e_${id}`, from: parentId, fromPort: port, to: id }
  return { graph: { ...graph, nodes: [...graph.nodes, node], edges: [...graph.edges, edge] }, id }
}

function below(graph: AutomationGraph, id: string): string[] {
  return childrenOf(graph, id).flatMap((child) => [child.id, ...below(graph, child.id)])
}

/** A condition takes everything under it along; what hangs under another block moves up to that block's place. */
export function removeNode(graph: AutomationGraph, id: string): AutomationGraph {
  const node = graph.nodes.find((n) => n.id === id)
  // A trigger goes only when another is left, and takes its branch along.
  if (!node || (isTrigger(node) && triggersOf(graph).length < 2)) return graph
  const into = graph.edges.find((e) => e.to === id)
  const gone = new Set([id, ...(node.type === 'condition' || isTrigger(node) ? below(graph, id) : [])])
  return {
    ...graph,
    nodes: graph.nodes.filter((n) => !gone.has(n.id)),
    edges: graph.edges.flatMap((e) => {
      if (gone.has(e.to)) return []
      if (!gone.has(e.from)) return [e]
      return into && node.type !== 'condition' ? [{ ...e, from: into.from, fromPort: into.fromPort }] : []
    }),
  }
}

/** A line drawn on the canvas: it replaces the way into `to`, since a block has exactly one. `null` when not allowed. */
export function connect(graph: AutomationGraph, from: string, port: Port, to: string): AutomationGraph | null {
  const source = graph.nodes.find((n) => n.id === from)
  const target = graph.nodes.find((n) => n.id === to)
  if (!source || !target || from === to || isTrigger(target) || !portsOf(source).includes(port) || below(graph, to).includes(from)) {
    return null
  }
  return { ...graph, edges: [...graph.edges.filter((e) => e.to !== to), { id: `e_${to}`, from, fromPort: port, to }] }
}

export function updateNode(graph: AutomationGraph, node: GraphNode): AutomationGraph {
  // An output has no way out: what hung under it moves up to its place.
  const into = graph.edges.find((e) => e.to === node.id)
  const edges =
    node.type === 'output'
      ? graph.edges.flatMap((e) => (e.from !== node.id ? [e] : into ? [{ ...e, from: into.from, fromPort: into.fromPort }] : []))
      : graph.edges
  return { ...graph, edges, nodes: graph.nodes.map((n) => (n.id === node.id ? node : n)) }
}

/** A condition's values as what was typed most likely is; while typing they stay text. */
export function typedRules(node: GraphNode): GraphNode {
  if (node.type !== 'condition') return node
  const { rules } = node.config as unknown as FlowCondition
  const typed = rules.map((r) => (typeof r.value === 'string' ? { ...r, value: ruleValue(r.cmp, r.value) } : r))
  return { ...node, config: { ...node.config, rules: typed } }
}

/** The blocks on the way from the trigger to this one, top first (2.21: only their data is offered). */
export function ancestorsOf(graph: AutomationGraph, id: string): GraphNode[] {
  const found: GraphNode[] = []
  let at = id
  for (let edge = graph.edges.find((e) => e.to === at); edge && found.length < graph.nodes.length; edge = graph.edges.find((e) => e.to === at)) {
    at = edge.from
    const node = graph.nodes.find((n) => n.id === at)
    if (node) found.unshift(node)
  }
  return found
}

export const actionsOf = (graph: AutomationGraph): FlowAction[] =>
  graph.nodes.filter((n) => !isTrigger(n) && n.type !== 'condition' && n.type !== 'automation_call').map(actionOf)

export function isNodeDone(node: GraphNode): boolean {
  const config = node.config as Record<string, unknown>
  if (node.type === 'trigger_event') return !!config.eventType
  if (node.type === 'trigger_manual') return areInputsComplete((config.inputs as ManualInputParam[] | undefined) ?? [])
  if (node.type === 'trigger_schedule') return isScheduleComplete(config as unknown as ScheduleSettings)
  if (node.type === 'condition') {
    const rules = (config as unknown as FlowCondition).rules ?? []
    return rules.length > 0 && areRulesDone(rules)
  }
  if (node.type === 'automation_call') return !!config.automationId
  return isActionDone(actionOf(node))
}

export const isGraphDone = (graph: AutomationGraph) =>
  graph.nodes.some((n) => [...ACTION_TYPES, ...SCENE_TYPES].includes(n.type as StepType)) && graph.nodes.every(isNodeDone)

export interface DataEntry {
  path: string
  label: string
}

interface Schema {
  type?: string
  title?: string
  properties?: Record<string, Schema>
  items?: Schema
}

function schemaEntries(schema: Schema | null | undefined, path: string, depth = 0): DataEntry[] {
  if (!schema || depth >= 3) return []
  if (schema.items) return schemaEntries(schema.items, `${path}[0]`, depth)
  return Object.entries(schema.properties ?? {}).flatMap(([name, child]) => [
    { path: `${path}.${name}`, label: child.title ?? name },
    ...schemaEntries(child, `${path}.${name}`, depth + 1),
  ])
}

type Field = AutomationCatalog['triggers'][number]['fields'][number]

function fieldEntries(fields: Field[], path: string, depth = 0): DataEntry[] {
  if (depth >= 3) return []
  return fields.flatMap((f) => [
    { path: `${path}.${f.name}`, label: f.title },
    ...fieldEntries(f.fields ?? [], f.type === 'array' ? `${path}.${f.name}[0]` : `${path}.${f.name}`, depth + 1),
  ])
}

export function catalogTrigger(graph: AutomationGraph, catalog: AutomationCatalog, node = triggerOf(graph)) {
  const config = node?.config ?? {}
  return catalog.triggers.find(
    (c) => c.source === config.source && c.eventType === config.eventType && (c.deviceId ?? null) === (config.deviceId ?? null),
  )
}

/** The "Data" tree of one block: the trigger's data, the results of the blocks above it and what every run knows. */
export function dataOf(graph: AutomationGraph, id: string, catalog: AutomationCatalog, household: boolean): DataEntry[] {
  const trigger = rootOf(graph, id)
  const entries: DataEntry[] = []
  if (trigger?.type === 'trigger_manual') {
    const inputs = (trigger.config.inputs as ManualInputParam[] | undefined) ?? []
    entries.push(...inputs.filter((i) => i.name).map((i) => ({ path: `input.${i.name}`, label: i.label || i.name })))
  } else if (trigger?.type === 'trigger_event') {
    entries.push(...fieldEntries(catalogTrigger(graph, catalog, trigger)?.fields ?? [], 'trigger.data'))
    entries.push({ path: 'trigger.summary', label: 'trigger.summary' })
  }
  for (const node of ancestorsOf(graph, id)) {
    const base = `nodes.${node.id}`
    if (node.type === 'mcp_tool') {
      const tool = catalog.actions.find((a) => a.tool === node.config.tool)
      entries.push({ path: `${base}.result`, label: tool?.title ?? node.id })
      entries.push(...schemaEntries((tool?.outputSchema ?? tool?.sampleSchema) as Schema | undefined, `${base}.result`))
    } else if (node.type === 'automation_call') {
      const called = catalog.callableAutomations?.find((c) => c.id === node.config.automationId)
      entries.push({ path: `${base}.status`, label: `${base}.status` })
      entries.push(...(called?.outputs ?? []).map((name) => ({ path: `${base}.result.${name}`, label: name })))
    } else if (node.type === 'ask_jarvis') {
      entries.push({ path: `${base}.text`, label: `${base}.text` })
      const fields = Object.keys((node.config.responseSchema as Record<string, string> | undefined) ?? {})
      entries.push(...fields.map((name) => ({ path: `${base}.json.${name}`, label: name })))
    } else if (node.type === 'filter') {
      entries.push({ path: `${base}.items`, label: `${base}.items` }, { path: `${base}.count`, label: `${base}.count` })
    } else if (node.type === 'notify') {
      entries.push({ path: `${base}.sent`, label: `${base}.sent` })
    } else if (node.type === 'webhook') {
      entries.push({ path: `${base}.status`, label: `${base}.status` })
    }
  }
  entries.push({ path: 'now', label: 'now' })
  if (household) entries.push({ path: 'household.name', label: 'household.name' }, { path: 'me.name', label: 'me.name' })
  return entries
}
