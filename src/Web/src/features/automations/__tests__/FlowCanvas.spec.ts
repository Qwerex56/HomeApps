import { describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { i18n } from '@/shared/i18n'
import FlowCanvas from '../components/FlowCanvas.vue'
import { templateGraph } from '../templates'

vi.stubGlobal('ResizeObserver', class { observe() {} unobserve() {} disconnect() {} })
// jsdom does not measure SVG text, which the labels of the ways out ask for.
Object.assign(SVGElement.prototype, { getBBox: () => ({ x: 0, y: 0, width: 0, height: 0 }) })

describe('canvas', () => {
  it('draws every block with its step of a run (2.37)', async () => {
    const graph = templateGraph('temperature', 'Household', 'u1', 'Zimno')
    const wrapper = mount(FlowCanvas, {
      props: { graph, actions: [], steps: [{ nodeId: 'condition', status: 'Succeeded', durationMs: 1, summary: 'tak' }] },
      global: { plugins: [i18n] },
      attachTo: document.body,
    })
    await flushPromises()

    expect(wrapper.findAll('[data-node]')).toHaveLength(3)
    expect(wrapper.find('[data-node="condition"]').text()).toContain('tak')
    wrapper.unmount()
  })

  it('shows a gone field on its block (2.28)', async () => {
    const graph = templateGraph('temperature', 'Household', 'u1', 'Zimno')
    const warnings = [{ nodeId: 'condition', field: 'temperature', source: 'salon', sourceVersion: '2.0' }]
    const wrapper = mount(FlowCanvas, { props: { graph, actions: [], warnings }, global: { plugins: [i18n] }, attachTo: document.body })
    await flushPromises()

    expect(wrapper.find('[data-node="condition"] [data-test="node-warning"]').text()).toContain('salon 2.0')
    expect(wrapper.findAll('[data-test="node-warning"]')).toHaveLength(1)
    wrapper.unmount()
  })
})
