import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ConfirmationService from 'primevue/confirmationservice'
import ToastService from 'primevue/toastservice'
import Tooltip from 'primevue/tooltip'
import { i18n } from '@/shared/i18n'
import { householdsApi, type MyHousehold } from '@/features/households/api'
import { appsApi } from '../appsApi'
import ConnectedAppsPage from '../pages/ConnectedAppsPage.vue'

afterEach(() => vi.restoreAllMocks())

async function page() {
  vi.spyOn(householdsApi, 'mine').mockResolvedValue([{ id: 'h1', name: 'Domek' } as MyHousehold])
  const wrapper = mount(ConnectedAppsPage, {
    global: {
      plugins: [i18n, PrimeVue, ToastService, ConfirmationService, [VueQueryPlugin, { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) }]],
      directives: { tooltip: Tooltip },
    },
  })
  await flushPromises()
  return wrapper
}

// household-events 2.13: the person sees what each app receives.
describe('connected apps', () => {
  it('shows the granted event scopes and the webhook host', async () => {
    vi.spyOn(appsApi, 'connected').mockResolvedValue([{
      id: 'a', clientId: 'app', name: 'Agent', connectedAt: '2026-12-04T10:00:00Z', lastUsedAt: '2026-12-04T10:00:00Z',
      eventsRead: true, eventsWebhook: true, eventsLocation: false, eventsAccount: false, eventsHouseholdIds: ['h1'],
      eventsWebhookHost: 'agent.example.com',
    }])

    const text = (await page()).text()

    expect(text).toContain('agent.example.com')
    expect(text).toContain('Domek')
    expect(text).not.toContain('Zdarzenia lokalizacji')
  })

  it('says so when the list cannot be loaded', async () => {
    vi.spyOn(appsApi, 'connected').mockRejectedValue(new Error('down'))

    const wrapper = await page()

    expect(wrapper.find('.p-message-error').exists()).toBe(true)
    expect(wrapper.text()).not.toContain('Nie połączyłeś jeszcze żadnej aplikacji.')
  })
})
