import { describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import { i18n } from '@/shared/i18n'
import type { Automation } from '../api'
import AutomationCard from '../components/AutomationCard.vue'
import FlowEditor from '../components/FlowEditor.vue'

vi.stubGlobal('matchMedia', () => ({ matches: false, addEventListener: () => undefined, removeEventListener: () => undefined }))

const automation = {
  id: 'a1',
  name: 'Zimno',
  enabled: true,
  approvalStatus: 'Approved',
  graph: {
    version: 2,
    nodes: [
      { id: 'start', type: 'trigger_event', position: { x: 0, y: 0 }, config: { scope: 'Household', source: 'devices', eventType: 'device.state', field: 'humidity' } },
      { id: 'if', type: 'condition', position: { x: 1, y: 0 }, config: { op: 'and', rules: [{ field: 'co2', cmp: 'gt', value: 1 }] } },
    ],
    edges: [{ id: 'e1', from: 'start', fromPort: 'out', to: 'if' }],
  },
  canEdit: true,
  warnings: [
    { nodeId: 'start', field: 'humidity', source: 'salon', sourceVersion: '2.0' },
    { nodeId: 'if', field: 'co2', source: 'salon', sourceVersion: null },
  ],
} as unknown as Automation

const global = { plugins: [i18n, PrimeVue, ToastService] }

describe('gone field warnings', () => {
  it('lists them on the card', () => {
    const wrapper = mount(AutomationCard, { props: { automation }, global })
    expect(wrapper.findAll('[data-test="warning"]')).toHaveLength(2)
    expect(wrapper.text()).toContain('Pole humidity zniknęło w salon 2.0.')
  })

  it('puts each at its block in the editor', () => {
    const wrapper = mount(FlowEditor, {
      props: { automation, catalog: { triggers: [], actions: [] }, householdId: 'h1', me: 'u1', people: [], isAdmin: true },
      global: { ...global, stubs: { ActionEditor: true, ApprovalConfirmDialog: true } },
    })
    expect(wrapper.find('[data-test="trigger-warning"]').text()).toContain('humidity')
    expect(wrapper.find('[data-test="condition-warning"]').text()).toContain('co2')
  })
})
