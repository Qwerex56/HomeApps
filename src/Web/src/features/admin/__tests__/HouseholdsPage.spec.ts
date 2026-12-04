import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import ConfirmationService from 'primevue/confirmationservice'
import { i18n } from '@/shared/i18n'
import { useSessionStore } from '@/features/auth/session'
import { householdsApi } from '@/features/households/api'
import HouseholdsPage from '../pages/HouseholdsPage.vue'

async function render(role: 'Admin' | 'Owner') {
  useSessionStore().accessToken = `x.${btoa(JSON.stringify({ sub: 'u1', role }))}.x`
  const wrapper = mount(HouseholdsPage, {
    global: {
      plugins: [
        i18n,
        PrimeVue,
        ToastService,
        ConfirmationService,
        [VueQueryPlugin, { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) }],
      ],
      stubs: { RouterLink: true },
    },
  })
  await flushPromises()
  return wrapper
}

describe('HouseholdsPage event settings', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.restoreAllMocks()
    vi.spyOn(householdsApi, 'all').mockResolvedValue([])
    vi.spyOn(householdsApi, 'serverSettings').mockResolvedValue({ maxBusEventDays: 14, defaultMaxBusEventDays: 30 })
  })

  it('lets the server Owner save the limit', async () => {
    const update = vi
      .spyOn(householdsApi, 'updateServerSettings')
      .mockResolvedValue({ maxBusEventDays: 14, defaultMaxBusEventDays: 30 })
    const wrapper = await render('Owner')

    await wrapper.find('[data-testid=event-settings] form').trigger('submit')
    await flushPromises()

    expect(update).toHaveBeenCalledWith(14)
  })

  it('shows no editor to a server Admin', async () => {
    const wrapper = await render('Admin')

    expect(wrapper.find('[data-testid=event-settings]').exists()).toBe(false)
    expect(householdsApi.serverSettings).not.toHaveBeenCalled()
  })
})
