import { describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { flushPromises, mount } from '@vue/test-utils'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import ConfirmationService from 'primevue/confirmationservice'
import { i18n } from '@/shared/i18n'
import { useSessionStore } from '@/features/auth/session'
import { llmSettingsApi } from '../llmSettings'
import JarvisSettingsPage from '../pages/JarvisSettingsPage.vue'

const settings = { baseUrl: 'https://models.test/v1', model: 'gpt-test', apiKeySet: true, timeoutSeconds: 20, allowScopedModels: true }

async function render(role: string = 'Admin') {
  const pinia = createPinia()
  setActivePinia(pinia)
  useSessionStore().accessToken = `x.${btoa(JSON.stringify({ sub: 'u1', role }))}.x`
  vi.spyOn(llmSettingsApi, 'get').mockResolvedValue(settings)
  const wrapper = mount(JarvisSettingsPage, {
    global: {
      plugins: [
        pinia,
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

describe('JarvisSettingsPage', () => {
  it('fills the form from the server and never shows a key, only that one is stored', async () => {
    const wrapper = await render()

    const inputs = wrapper.findAll('input').map((i) => i.element.value)
    expect(inputs).toContain('https://models.test/v1')
    expect(inputs).toContain('gpt-test')
    expect(wrapper.find('input[type="password"]').element.getAttribute('placeholder')).toContain('Klucz jest zapisany')
  })

  it('saves without a key when the field is empty, so the stored key stays', async () => {
    const wrapper = await render()
    const save = vi.spyOn(llmSettingsApi, 'save').mockResolvedValue(settings)

    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(save).toHaveBeenCalledWith({ baseUrl: 'https://models.test/v1', model: 'gpt-test', timeoutSeconds: 20 })
  })

  it('lets only the Owner change the global switch', async () => {
    const admin = await render('Admin')
    expect(admin.find('#allow-scoped-models').attributes('disabled')).toBeDefined()

    const owner = await render('Owner')
    expect(owner.find('#allow-scoped-models').attributes('disabled')).toBeUndefined()
    const save = vi.spyOn(llmSettingsApi, 'save').mockResolvedValue(settings)
    await owner.find('form').trigger('submit')
    await flushPromises()
    expect(save).toHaveBeenCalledWith(expect.objectContaining({ allowScopedModels: true }))
  })

  it('says so when the model has no tool calling', async () => {
    const wrapper = await render()
    vi.spyOn(llmSettingsApi, 'test').mockResolvedValue({ ok: false, toolsSupported: false, error: 'tools not supported' })

    await wrapper.findAll('button').find((b) => b.text() === 'Testuj połączenie')!.trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Model nie obsługuje wywoływania narzędzi')
  })

  it('tests the connection and shows the answer', async () => {
    const wrapper = await render()
    vi.spyOn(llmSettingsApi, 'test').mockResolvedValue({ ok: false, error: 'HTTP 401' })

    await wrapper.findAll('button').find((b) => b.text() === 'Testuj połączenie')!.trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Model nie odpowiada: HTTP 401')
  })

  it('shows the failure reason, not the tool calling note, when the check fails', async () => {
    const wrapper = await render()
    vi.spyOn(llmSettingsApi, 'test').mockResolvedValue({ ok: false, toolsSupported: false, error: 'HTTP 401' })

    await wrapper.findAll('button').find((b) => b.text() === 'Testuj połączenie')!.trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Model nie odpowiada: HTTP 401')
    expect(wrapper.text()).not.toContain('Model nie obsługuje wywoływania narzędzi')
  })
})
