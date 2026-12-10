import { afterEach, describe, expect, it, vi } from 'vitest'
import { ref } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createMemoryHistory, createRouter } from 'vue-router'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import { i18n } from '@/shared/i18n'
import { householdsApi, type Household } from '../api'
import HouseholdPage from '../pages/HouseholdPage.vue'

// automations 2.32: a Guest has the Automations tab (what is for guests); someone without a role does not.
vi.mock('@/features/plugins/registry', () => ({
  useHouseholdPlugins: () => ({ enabled: ref([]) }),
  localized: (value: unknown) => String(value),
}))
vi.mock('@/features/homemix/api', () => ({
  useInstallations: () => ({ data: ref([]) }),
}))

const routes = [
  { path: '/', name: 'home', component: { template: '<div />' } },
  {
    path: '/households/:id',
    component: { template: '<div />' },
    children: [
      { path: '', name: 'household', redirect: { name: 'household-members' } },
      { path: 'members', name: 'household-members', component: { template: '<div />' } },
      { path: 'widgets', name: 'household-widgets', component: { template: '<div />' } },
      { path: 'devices', name: 'household-devices', component: { template: '<div />' } },
      { path: 'automations', name: 'household-automations', component: { template: '<div />' } },
      { path: 'settings', name: 'household-settings', component: { template: '<div />' } },
    ],
  },
]

function household(myRole: string): Household {
  return { id: 'h1', name: 'Dom', myRole, guestLink: null } as unknown as Household
}

async function openAutomationsAs(myRole: string) {
  setActivePinia(createPinia())
  vi.spyOn(householdsApi, 'get').mockResolvedValue(household(myRole))
  const router = createRouter({ history: createMemoryHistory(), routes })
  await router.push('/households/h1/automations')
  const wrapper = mount(HouseholdPage, {
    props: { id: 'h1' },
    global: {
      plugins: [
        router,
        i18n,
        PrimeVue,
        [VueQueryPlugin, { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) }],
      ],
      stubs: { RouterView: true, RouterLink: { template: '<a><slot /></a>' }, OwnershipBanner: true },
    },
  })
  await flushPromises()
  await flushPromises()
  return { wrapper, router }
}

afterEach(() => {
  vi.restoreAllMocks()
})

describe('household automations tab (2.26)', () => {
  it('keeps a Guest on the automations tab', async () => {
    const { router, wrapper } = await openAutomationsAs('Guest')

    expect(router.currentRoute.value.name).toBe('household-automations')
    expect(wrapper.html()).toContain(i18n.global.t('households.tabs.automations'))
  })

  it('sends someone outside the household back to the main page', async () => {
    const { router, wrapper } = await openAutomationsAs('')

    expect(router.currentRoute.value.name).toBe('household-members')
    expect(wrapper.html()).not.toContain(i18n.global.t('households.tabs.automations'))
  })

  it('keeps a Member on the automations tab', async () => {
    const { router, wrapper } = await openAutomationsAs('Member')

    expect(router.currentRoute.value.name).toBe('household-automations')
    expect(wrapper.html()).toContain(i18n.global.t('households.tabs.automations'))
  })
})
