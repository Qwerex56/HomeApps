import { describe, expect, it } from 'vitest'
import { AxiosError, AxiosHeaders } from 'axios'
import { useSubmit } from '../useSubmit'

function fail(status: number, data: unknown) {
  return new AxiosError('failed', undefined, undefined, undefined, {
    status,
    statusText: '',
    headers: {},
    config: { headers: new AxiosHeaders() },
    data,
  })
}

describe('useSubmit', () => {
  it('puts validation messages on their fields, camelCased', async () => {
    const form = useSubmit()
    await form.submit(() => Promise.reject(fail(400, { status: 400, errors: { BaseUrl: ['Zły adres.'] } })))

    expect(form.fieldErrors.value).toEqual({ baseUrl: ['Zły adres.'] })
    expect(form.formError.value).toBeNull()
  })

  it('drops the wrapping prefix from the field names', async () => {
    const form = useSubmit('profile.')
    await form.submit(() => Promise.reject(fail(400, { status: 400, errors: { 'profile.displayName': ['Za krótka.'] } })))

    expect(form.fieldErrors.value).toEqual({ displayName: ['Za krótka.'] })
  })

  it('shows an application error for the whole form when there are no field errors', async () => {
    const form = useSubmit()
    await form.submit(() => Promise.reject(fail(400, { status: 400, code: 'jarvis.llm_key_required' })))

    expect(form.fieldErrors.value).toEqual({})
    expect(form.formError.value).toBeTruthy()
  })

  it('clears the previous errors on the next attempt', async () => {
    const form = useSubmit()
    await form.submit(() => Promise.reject(fail(400, { status: 400, errors: { Model: ['Brak.'] } })))
    await form.submit(() => Promise.resolve())

    expect(form.fieldErrors.value).toEqual({})
  })
})
