import { describe, expect, it } from 'vitest'
import { actionOf, isActionDone, needsConfirmation } from '../flow'
import { addNode, dataOf, emptyGraph, isGraphDone, updateNode } from '../graph'

const catalog = { triggers: [], actions: [] }

describe('the Ask Jarvis block', () => {
  const added = addNode(emptyGraph('Household', 'me'), 'trigger', 'out', 'ask_jarvis', 'me')
  const node = added.graph.nodes.find((n) => n.id === added.id)!
  const filled = {
    ...node,
    config: { prompt: 'Oceń', allowedTools: ['device_lock_set'], responseSchema: { decision: 'boolean' } },
  }

  it('needs a prompt and plain field names', () => {
    expect(isActionDone(actionOf(node))).toBe(false)
    expect(isActionDone(actionOf(filled))).toBe(true)
    expect(isActionDone(actionOf({ ...filled, config: { prompt: 'x', responseSchema: { 'powód': 'string' } } }))).toBe(false)
  })

  it('asks for no confirmation: choosing a tool is the consent', () => {
    expect(needsConfirmation([actionOf(filled)], [])).toBe(false)
  })

  it('offers its text and fields to the blocks below', () => {
    const next = addNode(updateNode(added.graph, filled), added.id, 'out', 'notify', 'me')
    const paths = dataOf(next.graph, next.id, catalog, true).map((e) => e.path)
    expect(paths).toContain(`nodes.${added.id}.text`)
    expect(paths).toContain(`nodes.${added.id}.json.decision`)
    expect(isGraphDone(updateNode(added.graph, filled))).toBe(false)
  })
})
