import { describe, expect, it } from 'vitest'
import type { CatalogAction } from '../api'
import { flowOf, graphOf, needsConfirmation, parseValue, isComplete, isFormShaped } from '../flow'

const tool: CatalogAction = {
  tool: 'device_therm_set',
  title: 'Set',
  description: null,
  group: 'device',
  source: 'devices',
  inputSchema: {},
  readOnly: false,
  needsConfirmation: true,
  account: false,
}

describe('flow', () => {
  it('reads typed values', () => {
    expect(parseValue('19,5')).toBe(19.5)
    expect(parseValue('true')).toBe(true)
    expect(parseValue('salon')).toBe('salon')
  })

  it('asks to confirm webhooks and asking tools only', () => {
    expect(needsConfirmation([{ kind: 'notify' }], [tool])).toBe(false)
    expect(needsConfirmation([{ kind: 'webhook' }], [tool])).toBe(true)
    expect(needsConfirmation([{ kind: 'mcp_tool', tool: tool.tool }], [tool])).toBe(true)
  })

  it('keeps a flow of the first shape when it becomes a graph and back', () => {
    const form = {
      name: 'Heating',
      trigger: { scope: 'Household' as const, source: 'devices', eventType: 'device.state' },
      condition: { op: 'and' as const, rules: [{ field: 'temperature', cmp: 'lt' as const, value: 19 }] },
      actions: [{ kind: 'mcp_tool' as const, tool: 'device_therm_set', args: { value: 'heat' } }, { kind: 'webhook' as const, webhook: { url: 'https://example.com/h' } }],
      elseActions: [{ kind: 'notify' as const, notify: { userIds: ['u1'], title: 't', body: 'b' } }],
    }

    const graph = graphOf(form)

    expect(graph.nodes.map((n) => n.id)).toEqual(['trigger', 'condition', 'then_1', 'then_2', 'else_1'])
    expect(graph.edges.map((e) => e.fromPort)).toEqual(['out', 'true', 'true', 'false'])
    expect(flowOf({ name: 'Heating', graph })).toMatchObject(form)
  })

  it('keeps filter and output blocks and their ids, and refuses a shape it would flatten', () => {
    const graph = graphOf({
      trigger: { scope: 'Account', source: '', eventType: '' },
      manual: { inputs: [] },
      condition: null,
      actions: [
        { id: 'then_2', kind: 'filter', filter: { list: '{{input.list}}', op: 'and', rules: [{ field: 'done', cmp: 'eq', value: false }] } },
        { kind: 'output', output: { values: { left: '{{nodes.then_2.count}}' } } },
      ],
      elseActions: [],
    })

    expect(graph.nodes.map((n) => n.id)).toEqual(['trigger', 'then_2', 'then_1'])
    expect(graphOf(flowOf({ name: 'a', graph }))).toEqual(graph)
    expect(isFormShaped({ name: 'a', graph })).toBe(true)
    expect(graph.edges.map((e) => e.from)).toEqual(['trigger', 'then_2'])
    const flat = { ...graph, edges: [graph.edges[0]!, { ...graph.edges[1]!, from: 'trigger' }] }
    expect(isFormShaped({ name: 'a', graph: flat })).toBe(false)
  })

  it('links a block under another only when it reads its data, and keeps the order of the list', () => {
    const say = (id: string, title: string) => ({ id, kind: 'notify' as const, notify: { userIds: ['u'], title, body: '' } })
    const actions = [say('a', 't'), say('b', 't'), say('c', 't'), say('d', '{{nodes.a.sent}} {{ nodes.b.sent }}'), say('e', 't')]
    const graph = graphOf({ trigger: { scope: 'Account', source: '', eventType: '' }, condition: null, actions, elseActions: [] })

    expect(graph.edges.map((e) => `${e.from}>${e.to}`)).toEqual(['trigger>a', 'a>b', 'trigger>c', 'b>d', 'trigger>e'])
    expect(flowOf({ name: 'a', graph }).actions.map((x) => x.id)).toEqual(['a', 'b', 'c', 'd', 'e'])
    expect(isFormShaped({ name: 'a', graph })).toBe(true)
  })
})

describe('manual and scheduled flows (automations 2.6, 2.10)', () => {
  const base = {
    name: 'a',
    trigger: { scope: 'Account' as const, source: '', eventType: '' },
    condition: null,
    actions: [{ kind: 'notify' as const, notify: { userIds: ['u'], title: 't', body: '' } }],
    elseActions: [],
  }

  it('round-trips the trigger and its settings', () => {
    const schedule = { mode: 'interval' as const, everyMinutes: 10 }
    const manual = { inputs: [{ name: 'room', type: 'text' as const }] }

    expect(flowOf({ name: 'a', graph: graphOf({ ...base, schedule }) }).schedule).toEqual(schedule)
    expect(flowOf({ name: 'a', graph: graphOf({ ...base, manual }) }).manual).toEqual(manual)
  })

  it('refuses an interval under 5 minutes', () => {
    expect(isComplete({ ...base, schedule: { mode: 'interval', everyMinutes: 4 } })).toBe(false)
    expect(isComplete({ ...base, schedule: { mode: 'interval', everyMinutes: 5 } })).toBe(true)
  })
})
