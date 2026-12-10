import { describe, expect, it } from 'vitest'
import { addNode, addTrigger, actionsOf, dataOf, emptyScene, isGraphDone, removeNode, triggersOf } from '../graph'

describe('scenes', () => {
  it('has a branch for every trigger, and keeps at least one', () => {
    const added = addTrigger(emptyScene('Household'), 'trigger_schedule', 'Household')
    const { graph } = addNode(added.graph, added.id, 'out', 'automation_call', 'me')
    expect(triggersOf(graph)).toHaveLength(2)

    const left = removeNode(graph, added.id)
    expect(left.nodes.map((n) => n.id)).toEqual(['trigger', 'call_1'])
    expect(removeNode(left, 'trigger')).toBe(left)
  })

  it('offers what a called automation gives back, and confirms no actions of its own', () => {
    const empty = emptyScene('Household')
    expect(isGraphDone(empty)).toBe(false)
    const graph = {
      ...empty,
      nodes: empty.nodes.map((n) => (n.id === 'call_1' ? { ...n, config: { automationId: 'a' } } : n)),
    }
    const next = addNode(graph, 'call_1', 'out', 'condition', 'me')
    const catalog = { triggers: [], actions: [], callableAutomations: [{ id: 'a', name: 'A', inputs: [], outputs: ['answer'] }] }

    expect(dataOf(next.graph, next.id, catalog, true).map((e) => e.path)).toContain('nodes.call_1.result.answer')
    expect(actionsOf(graph)).toEqual([])
  })
})
