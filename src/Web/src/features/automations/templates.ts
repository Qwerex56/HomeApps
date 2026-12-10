import type { AutomationGraph, AutomationScope } from './api'
import { graphOf, type FlowForm } from './flow'

export type TemplateKey = 'temperature' | 'daily' | 'button'

export const TEMPLATES: TemplateKey[] = ['temperature', 'daily', 'button']

/** automations §3: starting points; what depends on the household (the device) is left for the person to pick. */
export function templateGraph(key: TemplateKey, scope: AutomationScope, me: string, text: string): AutomationGraph {
  const notify = (id: string, title: string) => ({ id, kind: 'notify' as const, notify: { userIds: [me], title, body: '' } })
  const trigger = { scope, source: '', eventType: '' }
  const forms: Record<TemplateKey, Omit<FlowForm, 'name'>> = {
    temperature: {
      trigger,
      condition: { op: 'and', rules: [{ field: 'temperature', cmp: 'lt', value: 19 }] },
      actions: [notify('then_1', text)],
      elseActions: [],
    },
    daily: { trigger, schedule: { mode: 'daily', time: '08:00' }, condition: null, actions: [notify('then_1', text)], elseActions: [] },
    button: { trigger, manual: { inputs: [] }, condition: null, actions: [notify('then_1', text), notify('then_2', text)], elseActions: [] },
  }
  return graphOf(forms[key])
}
