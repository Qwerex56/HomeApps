import { describe, expect, it } from 'vitest'
import type { CatalogAction } from '../api'
import { needsConfirmation, parseValue } from '../flow'

const tool: CatalogAction = {
  tool: 'device_therm_set',
  title: 'Set',
  description: null,
  group: 'device',
  source: 'devices',
  inputSchema: {},
  readOnly: false,
  needsConfirmation: true,
  account: false,
}

describe('flow', () => {
  it('reads typed values', () => {
    expect(parseValue('19,5')).toBe(19.5)
    expect(parseValue('true')).toBe(true)
    expect(parseValue('salon')).toBe('salon')
  })

  it('asks to confirm webhooks and asking tools only', () => {
    expect(needsConfirmation([{ kind: 'notify' }], [tool])).toBe(false)
    expect(needsConfirmation([{ kind: 'webhook' }], [tool])).toBe(true)
    expect(needsConfirmation([{ kind: 'mcp_tool', tool: tool.tool }], [tool])).toBe(true)
  })
})
