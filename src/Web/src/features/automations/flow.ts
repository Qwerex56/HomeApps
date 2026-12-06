import type { Automation, CatalogAction, FlowAction, SaveAutomation } from './api'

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

export function isComplete(body: SaveAutomation) {
  const done = (a: FlowAction) =>
    a.kind === 'notify'
      ? !!a.notify?.userIds.length && !!a.notify.title.trim()
      : a.kind === 'webhook'
        ? !!a.webhook?.url.trim()
        : !!a.tool
  return (
    !!body.name.trim() &&
    !!body.trigger.eventType &&
    body.actions.length > 0 &&
    [...body.actions, ...body.elseActions].every(done) &&
    (!body.condition || body.condition.rules.every((r) => !!r.field && r.value !== ''))
  )
}
