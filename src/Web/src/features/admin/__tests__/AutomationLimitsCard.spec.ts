import { describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { flushPromises, mount } from '@vue/test-utils'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import InputNumber from 'primevue/inputnumber'
import ToastService from 'primevue/toastservice'
import { i18n } from '@/shared/i18n'
import { useSessionStore } from '@/features/auth/session'
import { llmSettingsApi } from '../llmSettings'
import AutomationLimitsCard from '../components/AutomationLimitsCard.vue'

const limits = { householdDaily: 50, accountDaily: 20, timeoutSeconds: 30, dailyBudgetUsd: null }

async function render(role: string) {
  const pinia = createPinia()
  setActivePinia(pinia)
  useSessionStore().accessToken = `x.${btoa(JSON.stringify({ sub: 'u1', role }))}.x`
  vi.spyOn(llmSettingsApi, 'automationLimits').mockResolvedValue(limits)
  const wrapper = mount(AutomationLimitsCard, {
    global: {
      plugins: [
        pinia,
        i18n,
        PrimeVue,
        ToastService,
        [VueQueryPlugin, { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) }],
      ],
    },
  })
  await flushPromises()
  return wrapper
}

describe('AutomationLimitsCard', () => {
  it('shows an Admin who is not the Owner the limits without letting them change any', async () => {
    const wrapper = await render('Admin')

    const inputs = wrapper.findAll('input')
    expect(inputs).toHaveLength(4)
    expect(inputs.every((i) => i.attributes('disabled') !== undefined)).toBe(true)
    expect(wrapper.text()).toContain(i18n.global.t('admin.jarvis.limits.ownerOnly'))
    expect(wrapper.find('button[type="submit"]').exists()).toBe(false)
  })

  it('lets the Owner save', async () => {
    const wrapper = await render('Owner')
    const save = vi.spyOn(llmSettingsApi, 'saveAutomationLimits').mockResolvedValue(limits)

    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(save).toHaveBeenCalledWith(limits)
    expect(wrapper.text()).not.toContain(i18n.global.t('admin.jarvis.limits.ownerOnly'))
  })

  it('does not send a cleared required number', async () => {
    const wrapper = await render('Owner')
    const save = vi.spyOn(llmSettingsApi, 'saveAutomationLimits').mockResolvedValue(limits)

    wrapper.findAllComponents(InputNumber)[0]!.vm.$emit('update:modelValue', null)
    await flushPromises()
    await wrapper.find('form').trigger('submit')

    expect(wrapper.find('button[type="submit"]').attributes('disabled')).toBeDefined()
    expect(save).not.toHaveBeenCalled()
  })
})
