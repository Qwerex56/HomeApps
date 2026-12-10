import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import PrimeVue from 'primevue/config'
import { i18n } from '@/shared/i18n'
import type { Automation } from '../api'
import AutomationCard from '../components/AutomationCard.vue'

describe('a pending scene card', () => {
  it('shows the admin every trigger and the real names of what it runs', () => {
    const automation = {
      id: 's',
      name: 'Evening',
      kind: 'Scene',
      enabled: false,
      approvalStatus: 'Pending',
      canEdit: true,
      canRun: false,
      graph: {
        version: 2,
        nodes: [
          { id: 'e', type: 'trigger_event', position: { x: 0, y: 0 }, config: { source: 'devices', eventType: 'device.state' } },
          { id: 's', type: 'trigger_schedule', position: { x: 0, y: 1 }, config: { mode: 'daily', time: '08:00' } },
          { id: 'c', type: 'automation_call', position: { x: 1, y: 0 }, config: { automationId: 'a' } },
        ],
        edges: [{ id: '1', from: 'e', fromPort: 'out', to: 'c' }],
      },
    } as unknown as Automation

    const text = mount(AutomationCard, {
      props: { automation, canDecide: true, names: { a: 'Lights' } },
      global: { plugins: [i18n, PrimeVue] },
    }).text()

    expect(text).toContain('devices · device.state')
    expect(text).toContain('08:00')
    expect(text).toContain('Lights')
    expect(text).not.toContain('undefined')
  })
})
