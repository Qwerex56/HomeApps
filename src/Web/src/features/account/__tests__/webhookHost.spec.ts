import { describe, expect, it } from 'vitest'
import { webhookHostOf } from '../appsApi'

// household-events 2.13: the person approves one https host.
describe('webhookHostOf', () => {
  it('takes the host of a bare name or an https address', () => {
    expect(webhookHostOf(' Agent.example.com ')).toBe('agent.example.com')
    expect(webhookHostOf('https://agent.example.com:8443/hook')).toBe('agent.example.com')
  })

  it('refuses other schemes and nonsense', () => {
    expect(webhookHostOf('http://agent.example.com')).toBe('')
    expect(webhookHostOf('not a host')).toBe('')
    expect(webhookHostOf('')).toBe('')
  })
})
