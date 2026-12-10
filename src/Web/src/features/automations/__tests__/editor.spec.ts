import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import PrimeVue from 'primevue/config'
import { i18n } from '@/shared/i18n'
import { automationsApi, type AutomationCatalog } from '../api'
import FlowEditor from '../components/FlowEditor.vue'
import { addNode, connect, dataOf, emptyGraph, removeNode, typedRules, updateNode } from '../graph'
import { TEMPLATES, templateGraph } from '../templates'

const catalog: AutomationCatalog = { triggers: [], actions: [] }

function width(wide: boolean) {
  vi.stubGlobal('matchMedia', () => ({ matches: wide, addEventListener: () => undefined, removeEventListener: () => undefined }))
}

const render = () =>
  mount(FlowEditor, {
    props: { catalog, automation: null, householdId: 'h1', me: 'u1', people: [] },
    global: { plugins: [i18n, PrimeVue], stubs: { FlowCanvas: true, ApprovalConfirmDialog: true } },
  })

afterEach(() => vi.unstubAllGlobals())

describe('graph', () => {
  const start = emptyGraph('Household', 'u1')

  it('offers data only from the blocks above (2.21)', () => {
    const first = addNode(start, 'trigger', 'out', 'filter', 'u1')
    const under = addNode(first.graph, first.id, 'out', 'notify', 'u1')
    const aside = addNode(under.graph, 'trigger', 'out', 'filter', 'u1')

    const paths = dataOf(aside.graph, under.id, catalog, true).map((e) => e.path)
    expect(paths).toContain(`nodes.${first.id}.items`)
    expect(paths).not.toContain(`nodes.${aside.id}.items`)
    expect(dataOf(aside.graph, aside.id, catalog, false).map((e) => e.path)).not.toContain('me.name')
  })

  it('keeps one way into a block and no loops', () => {
    const condition = addNode(start, 'trigger', 'out', 'condition', 'u1')
    const moved = connect(condition.graph, condition.id, 'false', 'then_1')!
    expect(moved.edges.filter((e) => e.to === 'then_1')).toEqual([{ id: 'e_then_1', from: condition.id, fromPort: 'false', to: 'then_1' }])
    expect(connect(moved, 'then_1', 'out', condition.id)).toBeNull()
    expect(connect(moved, 'then_1', 'out', 'trigger')).toBeNull()
    expect(removeNode(moved, condition.id).nodes.map((n) => n.id)).toEqual(['trigger'])
  })

  it('leaves nothing under a block that becomes an output', () => {
    const under = addNode(start, 'then_1', 'out', 'notify', 'u1')
    const next = updateNode(under.graph, { ...under.graph.nodes.find((n) => n.id === 'then_1')!, type: 'output', config: { values: {} } })
    expect(next.edges.filter((e) => e.from === 'then_1')).toEqual([])
    expect(next.edges.find((e) => e.to === under.id)?.from).toBe('trigger')
  })

  it('types a rule value only when asked to', () => {
    const added = addNode(start, 'trigger', 'out', 'condition', 'u1')
    const node = { ...added.graph.nodes.find((n) => n.id === added.id)!, config: { op: 'and', rules: [{ field: 't', cmp: 'lt', value: '19,5' }] } }
    expect(typedRules(node).config.rules).toEqual([{ field: 't', cmp: 'lt', value: 19.5 }])
  })

  it('starts the templates in the scope asked for', () => {
    for (const key of TEMPLATES) {
      expect(templateGraph(key, 'Account', 'u1', 'x').nodes[0]!.config.scope).toBe('Account')
    }
  })
})

describe('editor', () => {
  it('is a canvas on a wide screen and a list of cards on a phone (A16)', async () => {
    width(true)
    expect(render().find('[data-test="mobile-list"]').exists()).toBe(false)
    width(false)
    expect(render().find('[data-test="mobile-list"]').exists()).toBe(true)
  })

  it('tries the unsaved graph and marks what was left out (2.35)', async () => {
    width(false)
    const dryRun = vi.spyOn(automationsApi, 'dryRun').mockResolvedValue({
      runId: '0',
      status: 'Succeeded',
      outputs: {},
      steps: [{ nodeId: 'then_1', status: 'SkippedDryRun', durationMs: 0 }],
    })
    const wrapper = mount(FlowEditor, {
      props: { catalog, automation: null, householdId: 'h1', me: 'u1', people: [], template: { name: 'T', graph: templateGraph('daily', 'Household', 'u1', 'Hej') } },
      global: { plugins: [i18n, PrimeVue] },
    })
    await wrapper.find('[data-test="try"]').trigger('click')
    await wrapper.find('[data-test="dry-run-start"]').trigger('click')
    await flushPromises()

    expect(dryRun).toHaveBeenCalledWith(expect.objectContaining({ householdId: 'h1', scope: 'Household', inputs: {} }))
    expect(wrapper.find('[data-node="then_1"]').text()).toContain('pominięto (próba)')
  })
})
