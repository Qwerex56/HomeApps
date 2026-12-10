import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import ConfirmationService from 'primevue/confirmationservice'
import { i18n } from '@/shared/i18n'
import { householdPermissions, householdsApi, type Household, type HouseholdRole } from '@/features/households/api'
import { automationsApi, type Automation } from '../api'
import AutomationsPage from '../pages/AutomationsPage.vue'

vi.stubGlobal('ResizeObserver', class { observe() {} unobserve() {} disconnect() {} })
vi.stubGlobal('matchMedia', () => ({ matches: false, addEventListener: () => undefined, removeEventListener: () => undefined }))

function household(myRole: HouseholdRole): Household {
  return { id: 'h1', name: 'Dom', myRole, guestLink: null } as unknown as Household
}

function automation(name: string): Automation {
  return {
    id: '00000000-0000-0000-0000-000000000001',
    scope: 'Household',
    householdId: 'h1',
    authorUserId: 'u1',
    effectiveUserId: 'u1',
    name,
    enabled: true,
    approvalStatus: 'Approved',
    approvalReason: null,
    kind: 'Automation',
    graph: {
      version: 2,
      nodes: [{ id: 'trigger', type: 'trigger_event', position: { x: 80, y: 80 }, config: { scope: 'Household', source: 'devices', eventType: 'device.state' } }],
      edges: [],
    },
    allowMembersToRun: true,
    allowGuests: false,
    disabledByFailures: false,
    lastRunAt: null,
    lastRunStatus: null,
    lastError: null,
    updatedAt: '2026-12-01T10:00:00Z',
    canRun: false,
    canEdit: true,
  } as unknown as Automation
}

function render(myRole: HouseholdRole) {
  setActivePinia(createPinia())
  return mount(AutomationsPage, {
    props: { household: household(myRole), can: householdPermissions(myRole, false) },
    global: {
      plugins: [
        i18n,
        PrimeVue,
        ToastService,
        ConfirmationService,
        [VueQueryPlugin, { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) }],
      ],
    },
    attachTo: document.body,
  })
}

afterEach(() => {
  vi.restoreAllMocks()
  document.body.innerHTML = ''
})

describe('Automatyzacje domu (2.26, 2.29)', () => {
  it('gives a Guest only the list and the run button (2.32)', async () => {
    const forGuests = { ...automation('Brama'), canRun: true, canEdit: false }
    forGuests.graph = { version: 2, nodes: [{ id: 'trigger', type: 'trigger_manual', position: { x: 0, y: 0 }, config: { scope: 'Household' } }], edges: [] }
    vi.spyOn(automationsApi, 'list').mockResolvedValue([forGuests])
    const catalog = vi.spyOn(automationsApi, 'catalog')
    const run = vi.spyOn(automationsApi, 'run').mockResolvedValue({ runId: 'r', status: 'Succeeded', outputs: {}, steps: [] })

    const wrapper = render('Guest')
    await flushPromises()
    expect(wrapper.text()).not.toContain(i18n.global.t('automations.new'))
    expect(wrapper.find('[aria-label="' + i18n.global.t('automations.history') + '"]').exists()).toBe(false)
    await wrapper.find('[data-test="run"]').trigger('click')
    await flushPromises()

    expect(catalog).not.toHaveBeenCalled()
    expect(run).toHaveBeenCalledWith(forGuests.id, {})
  })

  it('lists a Member the household automations with their name', async () => {
    const list = vi.spyOn(automationsApi, 'list').mockResolvedValue([automation('Światło w salonie')])
    vi.spyOn(automationsApi, 'catalog').mockResolvedValue({ triggers: [], actions: [] } as never)
    vi.spyOn(householdsApi, 'names').mockResolvedValue([])

    const wrapper = render('Member')
    await flushPromises()

    expect(list).toHaveBeenCalledWith('h1')
    expect(wrapper.text()).toContain('Światło w salonie')
  })

  it('lets only an admin approve a waiting automation (2.27)', async () => {
    const waiting = { ...automation('Ogrzewanie'), enabled: false, approvalStatus: 'Pending' as const }
    vi.spyOn(automationsApi, 'list').mockResolvedValue([waiting])
    vi.spyOn(automationsApi, 'catalog').mockResolvedValue({ triggers: [], actions: [] } as never)
    vi.spyOn(householdsApi, 'names').mockResolvedValue([])
    const decide = vi.spyOn(automationsApi, 'decide').mockResolvedValue(waiting)

    const member = render('Member')
    await flushPromises()
    expect(member.find('[data-test="approve"]').exists()).toBe(false)
    member.unmount()

    const admin = render('Admin')
    await flushPromises()
    await admin.find('[data-test="approve"]').trigger('click')

    expect(decide).toHaveBeenCalledWith(waiting.id, true, null, waiting.updatedAt)
  })
})
