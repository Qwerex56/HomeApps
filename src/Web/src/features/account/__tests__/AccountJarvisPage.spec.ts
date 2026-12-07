import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import ConfirmationService from 'primevue/confirmationservice'
import { i18n } from '@/shared/i18n'
import { scopedModelApi, type AccountLlmSettings, type DesktopConsent } from '@/features/jarvis/scopedModelApi'
import AccountJarvisPage from '../pages/AccountJarvisPage.vue'

const account: AccountLlmSettings = {
  mode: 'MyDesktop',
  baseUrl: null,
  model: null,
  apiKeySet: false,
  timeoutSeconds: 10,
  allowScopedModels: true,
  desktopConnected: true,
  desktopModelName: 'llama3',
}
const consent: DesktopConsent = {
  householdId: 'h1',
  status: 'Pending',
  requestedBy: null,
  requestedAt: null,
  decidedAt: null,
  onlyHouseholdOrServer: false,
}

async function render(settings: AccountLlmSettings, consents: DesktopConsent[]) {
  vi.spyOn(scopedModelApi, 'account').mockResolvedValue(settings)
  vi.spyOn(scopedModelApi, 'consents').mockResolvedValue(consents)
  const wrapper = mount(AccountJarvisPage, {
    global: {
      plugins: [
        i18n,
        PrimeVue,
        ToastService,
        ConfirmationService,
        [VueQueryPlugin, { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) }],
      ],
    },
  })
  await flushPromises()
  return wrapper
}

afterEach(() => vi.restoreAllMocks())

describe('AccountJarvisPage', () => {
  it('shows whether my computer is connected and which model it serves', async () => {
    const wrapper = await render(account, [])

    const status = wrapper.find('[data-testid="desktop-status"]').text()
    expect(status).toContain('Połączono')
    expect(status).toContain('llama3')
    expect(wrapper.text()).toContain('Brak próśb o Twój komputer')
  })

  it('shows Offline and locks the form when own models are off', async () => {
    const wrapper = await render({ ...account, desktopConnected: false, allowScopedModels: false }, [])

    expect(wrapper.find('[data-testid="desktop-status"]').text()).toContain('Offline')
    expect(wrapper.find('[data-testid="scoped-disabled"]').exists()).toBe(true)
  })

  it('approves a pending request', async () => {
    const wrapper = await render(account, [consent])
    const decide = vi.spyOn(scopedModelApi, 'decideConsent').mockResolvedValue({ ...consent, status: 'Approved' })

    await wrapper.findAll('button').find((b) => b.text() === 'Akceptuj')!.trigger('click')
    await flushPromises()

    expect(decide).toHaveBeenCalledWith('h1', true)
  })

  it('asks before revoking an approved consent', async () => {
    const wrapper = await render(account, [{ ...consent, status: 'Approved' }])
    const revoke = vi.spyOn(scopedModelApi, 'revokeConsent').mockResolvedValue()

    await wrapper.findAll('button').find((b) => b.text() === 'Cofnij zgodę')!.trigger('click')
    await flushPromises()

    expect(revoke).not.toHaveBeenCalled()
  })

  it('tells when the model has no tool calling', async () => {
    const wrapper = await render({ ...account, mode: 'ServerDefault' }, [])
    vi.spyOn(scopedModelApi, 'testAccount').mockResolvedValue({ ok: false, toolsSupported: false, error: 'tools not supported' })

    await wrapper.findAll('button').find((b) => b.text() === 'Testuj')!.trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Model nie obsługuje wywoływania narzędzi')
  })

  it('shows the failure reason, not the tool calling note, when the check fails', async () => {
    const wrapper = await render({ ...account, mode: 'ServerDefault' }, [])
    vi.spyOn(scopedModelApi, 'testAccount').mockResolvedValue({ ok: false, toolsSupported: false, error: 'HTTP 401' })

    await wrapper.findAll('button').find((b) => b.text() === 'Testuj')!.trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Model nie odpowiada: HTTP 401')
    expect(wrapper.text()).not.toContain('Model nie obsługuje wywoływania narzędzi')
  })
})
