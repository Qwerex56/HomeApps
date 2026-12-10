import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import PrimeVue from 'primevue/config'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import Select from 'primevue/select'
import { i18n } from '@/shared/i18n'
import type { CallableAutomation, CallSettings } from '../api'
import SceneCallFields from '../components/SceneCallFields.vue'

const callable: CallableAutomation[] = [
  { id: 'a', name: 'Światła', inputs: [{ name: 'level', type: 'number', label: 'Poziom', default: 30 }], outputs: [] },
  { id: 'b', name: 'Rolety', inputs: [], outputs: ['answer'] },
]

const render = (modelValue: CallSettings) =>
  mount(SceneCallFields, { props: { modelValue, callable }, global: { plugins: [i18n, PrimeVue], stubs: { Select: true } } })

describe('SceneCallFields', () => {
  it('emits the picked automation with its name and no parameters yet', () => {
    const wrapper = render({ automationId: 'a', inputs: { level: 10 } })

    wrapper.findComponent(Select).vm.$emit('update:modelValue', 'b')

    const [[call, name]] = wrapper.emitted<[CallSettings, string]>('update:modelValue')!
    expect(call).toEqual({ automationId: 'b', inputs: {} })
    expect(name).toBe('Rolety')
  })

  it('asks for the parameters of the chosen automation and sends a number as a number', () => {
    const wrapper = render({ automationId: 'a', inputs: {} })

    const level = wrapper.findAllComponents(InputText).find((c) => c.attributes('data-input') === 'level')!
    expect(level.attributes('placeholder')).toBe('30')
    level.vm.$emit('update:modelValue', '45')

    const [[call]] = wrapper.emitted<[CallSettings]>('update:modelValue')!
    expect(call.inputs).toEqual({ level: 45 })
  })

  it('asks for nothing when the automation has no parameters', () => {
    const wrapper = render({ automationId: 'b', inputs: {} })

    expect(wrapper.findAllComponents(InputText)).toHaveLength(0)
  })

  it('removes its block on request', async () => {
    const wrapper = render({ automationId: 'b', inputs: {} })

    await wrapper.findComponent(Button).trigger('click')

    expect(wrapper.emitted('remove')).toHaveLength(1)
  })
})
