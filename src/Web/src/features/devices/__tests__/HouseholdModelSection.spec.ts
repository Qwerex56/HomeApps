import { afterEach, describe, expect, it, vi } from 'vitest'
import { AxiosError, AxiosHeaders } from 'axios'
import { flushPromises, mount } from '@vue/test-utils'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import { i18n } from '@/shared/i18n'
import { householdsApi, type Member } from '@/features/households/api'
import { scopedModelApi, type HouseholdLlmSettings } from '@/features/jarvis/scopedModelApi'
import HouseholdModelSection from '../components/HouseholdModelSection.vue'

vi.stubGlobal('matchMedia', () => ({ matches: false, addEventListener: () => undefined, removeEventListener: () => undefined }))

const base: HouseholdLlmSettings = { effectiveMode: 'Server', effectiveModel: null, allowScopedModels: true }
const admin: HouseholdLlmSettings = {
  ...base,
  mode: 'ExternalProvider',
  baseUrl: 'https://models.test/v1',
  model: 'm1',
  apiKeySet: true,
  timeoutSeconds: 10,
  onlyHouseholdOrServer: false,
  consentStatus: 'None',
}

function member(userId: string, role: Member['role']): Member {
  return { userId, displayName: userId, role } as Member
}

async function render(settings: HouseholdLlmSettings, canEdit: boolean) {
  vi.spyOn(scopedModelApi, 'household').mockResolvedValue(settings)
  vi.spyOn(householdsApi, 'members').mockResolvedValue([member('Ala', 'Owner'), member('Gosc', 'Guest'), member('Ola', 'Member')])
  const wrapper = mount(HouseholdModelSection, {
    props: { householdId: 'h1', canEdit },
    global: {
      plugins: [i18n, PrimeVue, ToastService, [VueQueryPlugin, { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) }]],
    },
  })
  await flushPromises()
  return wrapper
}

afterEach(() => vi.restoreAllMocks())

describe('HouseholdModelSection', () => {
  it('shows only the active model to a Guest or Member', async () => {
    const wrapper = await render({ ...base, effectiveMode: 'Household', effectiveModel: 'm1' }, false)

    expect(wrapper.find('[data-testid="active-model"]').text()).toContain('m1')
    expect(wrapper.find('form').exists()).toBe(false)
    expect(householdsApi.members).not.toHaveBeenCalled()
  })

  it('shows the form to an admin and never the stored key', async () => {
    const wrapper = await render(admin, true)

    expect(wrapper.find('form').exists()).toBe(true)
    expect((wrapper.find('#modelBaseUrl').element as HTMLInputElement).value).toBe('https://models.test/v1')
    expect(wrapper.find('input[type="password"]').attributes('placeholder')).toContain('Klucz jest zapisany')
  })

  it('locks the form with a banner when the Owner turned own models off', async () => {
    const wrapper = await render({ ...admin, allowScopedModels: false }, true)

    expect(wrapper.find('[data-testid="scoped-disabled"]').text()).toContain('Owner serwera wyłączył własne modele')
    expect(wrapper.find('#modelBaseUrl').attributes('disabled')).toBeDefined()
  })

  it('offers every member but Guests as the computer owner', async () => {
    const wrapper = await render({ ...admin, mode: 'MemberDesktop', consentStatus: 'Pending', desktopUserDisplayName: 'Ola' }, true)
    const select = wrapper.findComponent({ name: 'Select' })

    expect((select.props('options') as Member[]).map((m) => m.userId)).toEqual(['Ala', 'Ola'])
    expect(wrapper.find('[data-testid="consent-status"]').text()).toContain('Oczekuje na zgodę')
  })

  it('rejects a non-https address before sending', async () => {
    const wrapper = await render({ ...admin, baseUrl: 'http://models.test/v1' }, true)
    const save = vi.spyOn(scopedModelApi, 'saveHousehold')

    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(save).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('Adres musi zaczynać się od https://')
  })

  it('maps a blocked address from the server onto the address field', async () => {
    const wrapper = await render(admin, true)
    vi.spyOn(scopedModelApi, 'saveHousehold').mockRejectedValue(
      new AxiosError('bad', undefined, undefined, undefined, {
        status: 400,
        statusText: 'Bad Request',
        headers: {},
        config: { headers: new AxiosHeaders() },
        data: { status: 400, code: 'jarvis.llm_ssrf_blocked' },
      }),
    )

    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(wrapper.text()).toContain('Ten adres jest niedostępny dla modeli domu i konta')
  })

  it('shows an inline message when the model has no tool calling', async () => {
    const wrapper = await render(admin, true)
    vi.spyOn(scopedModelApi, 'testHousehold').mockResolvedValue({ ok: false, toolsSupported: false, error: 'tools not supported' })

    await wrapper.findAll('button').find((b) => b.text() === 'Testuj')!.trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Model nie obsługuje wywoływania narzędzi')
  })

  it('shows the failure reason, not the tool calling note, when the check fails', async () => {
    const wrapper = await render(admin, true)
    vi.spyOn(scopedModelApi, 'testHousehold').mockResolvedValue({ ok: false, toolsSupported: false, error: 'HTTP 401' })

    await wrapper.findAll('button').find((b) => b.text() === 'Testuj')!.trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Model nie odpowiada: HTTP 401')
    expect(wrapper.text()).not.toContain('Model nie obsługuje wywoływania narzędzi')
  })
})
