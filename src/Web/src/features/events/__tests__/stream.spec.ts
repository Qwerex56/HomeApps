import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { useSessionStore } from '@/features/auth/session'
import { connectEventStreamOnce, parseEventBlock } from '../stream'
import * as stream from '../stream'
import { RECONNECT_MS, useEventBusStream } from '../useEventBusStream'

function body(...chunks: string[]) {
  return new ReadableStream<Uint8Array>({
    start(controller) {
      for (const chunk of chunks) controller.enqueue(new TextEncoder().encode(chunk))
      controller.close()
    },
  })
}

describe('event stream', () => {
  it('reads the id of a recorded event and none of a live change', () => {
    expect(parseEventBlock('id: e1\nevent: bus_event\ndata: {"type":"t"}')).toMatchObject({ type: 'bus_event', id: 'e1' })
    expect(parseEventBlock('event: device_state\ndata: {"type":"device.state"}')).toMatchObject({ id: undefined })
    expect(parseEventBlock('event: ping\ndata: {}')).toEqual({ type: 'ping' })
  })

  it('sends Last-Event-ID, refreshes once on 401 and drops a block cut off at the end', async () => {
    const fetchImpl = vi
      .fn()
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(new Response(body('id: e2\r\nevent: bus_ev', 'ent\r\ndata: {}\r\n\r\nid: e3\nevent: bus_event\ndata: {}')))
    const seen: unknown[] = []

    await connectEventStreamOnce({
      lastEventId: 'e1',
      accessToken: () => 'old',
      refresh: async () => 'new',
      signal: new AbortController().signal,
      fetchImpl,
      onEvent: (event) => seen.push(event),
    })

    expect(seen).toHaveLength(1)
    expect(fetchImpl.mock.calls[1]![1].headers).toMatchObject({ Authorization: 'Bearer new', 'Last-Event-ID': 'e1' })
  })
})

describe('useEventBusStream', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    setActivePinia(createPinia())
  })
  afterEach(() => {
    vi.runOnlyPendingTimers()
    vi.useRealTimers()
    vi.restoreAllMocks()
  })

  it('keeps one connection for all holders and reconnects from the last event seen', async () => {
    const payload = btoa(JSON.stringify({ sub: 'u1' }))
    useSessionStore().accessToken = `x.${payload}.x`
    const calls: stream.ConnectEventStreamOptions[] = []
    const ends: (() => void)[] = []
    vi.spyOn(stream, 'connectEventStreamOnce').mockImplementation((options) => {
      calls.push(options)
      return new Promise<void>((resolve) => ends.push(resolve))
    })
    const listener = vi.fn()
    const Holder = defineComponent({
      setup() {
        useEventBusStream(listener)
        return () => h('div')
      },
    })

    const first = mount(Holder)
    const second = mount(Holder)
    expect(calls).toHaveLength(1)

    calls[0]!.onEvent({ type: 'ping', id: 'c1' })
    expect(listener).not.toHaveBeenCalled()
    ends[0]!()
    await vi.advanceTimersByTimeAsync(RECONNECT_MS)
    expect(calls[1]!.lastEventId).toBe('c1')

    calls[1]!.onEvent({ type: 'bus_event', id: 'e7', data: {} as never })
    expect(listener).toHaveBeenCalledTimes(2)
    ends[1]!()
    await vi.advanceTimersByTimeAsync(RECONNECT_MS)

    expect(calls).toHaveLength(3)
    expect(calls[2]!.lastEventId).toBe('e7')
    first.unmount()
    second.unmount()
    await vi.advanceTimersByTimeAsync(5000)
    expect(calls[2]!.signal.aborted).toBe(true)
  })
})
