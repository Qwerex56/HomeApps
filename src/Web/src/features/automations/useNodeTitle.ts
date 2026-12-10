import { useI18n } from 'vue-i18n'
import type { CatalogAction, GraphNode } from './api'
import { actionOf, describeAction } from './flow'

/** How a block names itself on the canvas, in the card list and in a run. */
export function useNodeTitle() {
  const { t } = useI18n()
  const title = (node: GraphNode) => node.label || t(`automations.node.${node.type}`)
  function detail(node: GraphNode, actions: CatalogAction[]) {
    const config = node.config as Record<string, unknown>
    if (node.type === 'trigger_event') return [config.source, config.eventType].filter(Boolean).join(' · ')
    if (node.type === 'trigger_schedule') return String(config.time ?? (config.everyMinutes ? `${config.everyMinutes} min` : ''))
    if (node.type === 'trigger_manual') return ''
    if (node.type === 'condition') {
      const rules = (config.rules as { field: string; cmp: string; value: unknown }[] | undefined) ?? []
      return rules.map((r) => `${r.field} ${t(`automations.compare.${r.cmp}`)} ${String(r.value)}`).join(', ')
    }
    return describeAction(actionOf(node), actions)
  }
  return { title, detail }
}
