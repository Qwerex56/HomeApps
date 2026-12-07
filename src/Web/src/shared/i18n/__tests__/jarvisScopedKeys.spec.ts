import { describe, expect, it } from 'vitest'
import { i18n } from '../index'

// Error codes of the scoped model API (jarvis-model-per-scope ADR 3.1) and the keys the Web UI reads for them.
const scopedErrorCodes = [
  'llm_ssrf_blocked',
  'scoped_models_disabled',
  'llm_desktop_member_invalid',
  'llm_key_required',
  'consent_not_found',
  'household_not_found',
]

describe('scoped model keys in pl.json', () => {
  it.each(scopedErrorCodes)('has a Polish message for jarvis.%s', (code) => {
    const key = `errors.jarvis.${code}`
    expect(i18n.global.te(key)).toBe(true)
    expect(i18n.global.t(key)).not.toBe(key)
  })

  it('has the Polish texts of the owner switch and the inline model check', () => {
    for (const key of ['admin.jarvis.allowScopedModels', 'jarvis.model.baseUrlHttps']) {
      expect(i18n.global.te(key), key).toBe(true)
    }
  })
})
