// The add-on side of the bridge: what an add-on calls instead of writing postMessage by hand.
import {
  PROTOCOL,
  isEvent,
  isResponse,
  type BridgeError,
  type DeviceFilter,
  type DeviceList,
  type DeviceState,
  type Document,
  type EventName,
  type Events,
  type HomeMixContext,
  type Member,
  type Method,
  type Methods,
  type Scope,
  type Push,
  type Theme,
  type Toast,
} from './protocol.js'

export class BridgeCallError extends Error {
  constructor(
    readonly code: string,
    message: string,
  ) {
    super(message)
  }
}

export interface HomeMix {
  context(): Promise<HomeMixContext>
  can(permission: string): Promise<boolean>
  resize(height?: number): Promise<void>
  navigate(path: string): Promise<void>
  /** From a widget: opens the add-on (one of its pages) in full, where the widget stands (the app or the wall tablet). */
  open(path?: string): Promise<void>
  data: {
    list<T = unknown>(collection: string, scope?: Scope): Promise<Document<T>[]>
    get<T = unknown>(collection: string, key: string, scope?: Scope): Promise<Document<T> | null>
    put<T = unknown>(
      collection: string,
      key: string,
      value: T,
      options?: { scope?: Scope; version?: number; expiresAt?: string },
    ): Promise<Document<T>>
    delete(collection: string, key: string, options?: { scope?: Scope; version?: number }): Promise<void>
  }
  members(): Promise<Member[]>
  toast(message: string, severity?: Toast['severity']): Promise<void>
  /** A notification to people's devices (capability notify); how many it was sent to. */
  push(notification: Push): Promise<number>
  /** Household devices (capabilities devices and devices.control); see docs/homemix-authoring.md, "Devices". */
  devices: {
    /** The household's devices; with filter.widget those the manifest matches, best first. */
    list(filter?: DeviceFilter): Promise<DeviceList>
    state(id: string): Promise<DeviceState>
    /** Needs devices.control; members and above, Devices answers when the device did. */
    set(id: string, control: string, value: unknown): Promise<void>
    /** New values of any device of the household as they arrive; returns the unsubscribe function. */
    onState(listener: (data: Events['device.state']) => void): () => void
  }
  /** Events of the bus (homemix.json events, docs/homemix-authoring.md). */
  events: {
    /** Announces a declared type; fails with rate_limited over 60 a minute. */
    publish(type: string, summary: string, data?: Record<string, unknown>): Promise<void>
    /** Events the add-on listens to as they arrive; returns the unsubscribe function. */
    on(listener: (event: Events['bus.event']) => void): () => void
  }
  on<E extends EventName>(event: E, listener: (data: Events[E]) => void): () => void
}

export interface ConnectOptions {
  /** The host's window; window.parent by default. */
  host?: Window
  /** The frame's own window (for listening); window by default. */
  self?: Window
  /** Milliseconds before a call without an answer fails. */
  timeout?: number
}

/** Connects to the host. One connection per page is enough; it is cheap to make more. */
export function connect(options: ConnectOptions = {}): HomeMix {
  const host = options.host ?? window.parent
  const self = options.self ?? window
  const timeout = options.timeout ?? 15_000
  let next = 1
  const pending = new Map<number, { resolve: (v: unknown) => void; reject: (e: unknown) => void }>()
  const listeners = new Map<EventName, Set<(data: unknown) => void>>()

  self.addEventListener('message', (event: MessageEvent) => {
    if (event.source !== host) return
    if (isResponse(event.data)) {
      const call = pending.get(event.data.id)
      if (!call) return
      pending.delete(event.data.id)
      const error = event.data.error as BridgeError | undefined
      if (error) call.reject(new BridgeCallError(error.code, error.message))
      else call.resolve(event.data.result)
    } else if (isEvent(event.data)) {
      listeners.get(event.data.event)?.forEach((listener) => listener(event.data.data))
    }
  })

  function call<M extends Method>(method: M, params?: Methods[M]['params']): Promise<Methods[M]['result']> {
    const id = next++
    return new Promise((resolve, reject) => {
      pending.set(id, { resolve: resolve as (v: unknown) => void, reject })
      setTimeout(() => {
        if (pending.delete(id)) reject(new BridgeCallError('homemix.timeout', `No answer to ${method}.`))
      }, timeout)
      // Through JSON: what goes to HomeApps is JSON anyway, and a framework's reactive proxy (Vue's ref of an
      // object) cannot be cloned by postMessage.
      const plain = params === undefined ? undefined : JSON.parse(JSON.stringify(params))
      host.postMessage({ homemix: PROTOCOL, id, method, params: plain }, '*')
    })
  }

  function listen<E extends EventName>(event: E, listener: (data: Events[E]) => void) {
    const set = listeners.get(event) ?? new Set()
    listeners.set(event, set)
    set.add(listener as (data: unknown) => void)
    return () => set.delete(listener as (data: unknown) => void)
  }

  return {
    context: () => call('context'),
    can: (permission) => call('can', { permission }),
    resize: async (height) => {
      // The body's own height: the document's is at least the frame's, so it would never shrink.
      await call('resize', { height: Math.ceil(height ?? self.document.body.getBoundingClientRect().height) })
    },
    navigate: async (path) => {
      await call('navigate', { path })
    },
    open: async (path) => {
      await call('open', { path: path ?? '' })
    },
    data: {
      list: (collection, scope) => call('data.list', { collection, scope }) as never,
      get: (collection, key, scope) => call('data.get', { collection, key, scope }) as never,
      put: (collection, key, value, o) => call('data.put', { collection, key, value, ...o }) as never,
      delete: async (collection, key, o) => {
        await call('data.delete', { collection, key, ...o })
      },
    },
    devices: {
      list: (filter) => call('devices.list', filter),
      state: (id) => call('devices.state', { id }),
      set: async (id, control, value) => {
        await call('devices.set', { id, control, value })
      },
      onState: (listener) => listen('device.state', listener),
    },
    events: {
      publish: async (type, summary, data) => {
        await call('events.publish', { type, summary, data })
      },
      on: (listener) => listen('bus.event', listener),
    },
    members: () => call('members'),
    toast: async (message, severity) => {
      await call('toast', { message, severity })
    },
    push: async (notification) => (await call('notify.push', notification)).recipients,
    on: listen,
  }
}

/** Keeps the frame as tall as its content (a widget or page grows with it). */
export function autoResize(homemix: HomeMix, element: Element = document.body) {
  const observer = new ResizeObserver(() => void homemix.resize())
  observer.observe(element)
  return () => observer.disconnect()
}

/** Applies the host's theme to this document: its CSS variables, and the classes hm-dark (and app-dark for PrimeVue). */
export function applyTheme(theme: Theme, root: HTMLElement = document.documentElement) {
  for (const [name, value] of Object.entries(theme.vars)) root.style.setProperty(name, value)
  root.classList.toggle('hm-dark', theme.dark)
  root.classList.toggle('app-dark', theme.dark)
}

/** The @home-apps/css classes for where the add-on stands: hm-page or hm-widget, hm-size-*, hm-wall on the tablet. */
export function layoutClasses(context: Pick<HomeMixContext, 'widget'>): string[] {
  const widget = context.widget
  if (!widget) return ['hm-page']
  return ['hm-widget', `hm-size-${widget.size.toLowerCase()}`, ...(widget.place === 'Wall' ? ['hm-wall'] : [])]
}

const LAYOUT = ['hm-page', 'hm-widget', 'hm-size-small', 'hm-size-medium', 'hm-size-large', 'hm-wall']

/** Sets layoutClasses on this document (useHomeMix does it for Vue add-ons). */
export function applyLayout(context: Pick<HomeMixContext, 'widget'>, root: HTMLElement = document.documentElement) {
  root.classList.remove(...LAYOUT)
  root.classList.add(...layoutClasses(context))
}
