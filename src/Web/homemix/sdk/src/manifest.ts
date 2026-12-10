// homemix.json (docs/homemix.md, "The package") and the same checks the server makes, for `homemix check`.
import type { Capability, HouseholdRole, WidgetPlace, WidgetSize } from './protocol.js'

export interface LocalizedText {
  pl: string
  en?: string
}

export interface DeviceMatch {
  capability?: string
  role?: string
  model?: string
  pick?: 'manual'
}

/** A server-side reaction to a household device (docs/homemix-authoring.md, "Triggers"). The device kinds need the `devices` capability. */
export interface AddonTrigger {
  /** Names it in the household's list; defaults to the script's file name. */
  id?: string
  on: 'state' | 'event' | 'bus'
  /** bus: who announces the event, and which; "source:type" must be in events.listens. */
  source?: string
  type?: string
  capability?: string
  role?: string
  model?: string
  /** state: the value that changed (any change when left out). */
  field?: string
  /** event: the event's name (any event when left out). */
  name?: string
  /** A path under triggers/ in the package, run like a script tool with ctx.trigger and ctx.devices. */
  script: string
}

export interface AddonEvents {
  /** At most 20 types the add-on announces, with their data. */
  publishes?: { type: string; title: LocalizedText; data?: Record<string, DataField> }[]
  /** At most 20, each "source:type", e.g. devices:device.event.button. */
  listens?: string[]
}

export interface HomeMixManifest {
  homemixVersion: 1
  id: string
  version: string
  requires: { homeApps: string }
  name: LocalizedText
  description?: LocalizedText
  icon?: string
  targets?: ('Household' | 'User')[]
  entry: string
  pages?: { path: string; title: LocalizedText; menu?: boolean }[]
  widgets?: {
    id: string
    title: LocalizedText
    /** The default size (Medium). */
    size?: WidgetSize
    /** Every size the widget can be shown in; admins pick one. Defaults to [size]. */
    sizes?: WidgetSize[]
    places?: WidgetPlace[]
    entry?: string
    /** Which devices it is for: capability, then role, then model; pick manual = an admin chooses from the matching list. */
    devices?: DeviceMatch[]
  }[]
  capabilities?: Capability[]
  network?: string[]
  permissions?: { id: string; minRole: HouseholdRole }[]
  jarvis?: boolean
  /** What JARVIS may do with the add-on's data, as `{id}_{name}` tools (docs/homemix.md, "JARVIS"). */
  tools?: AddonTool[]
  /** A collection JARVIS reads as `{id}_summary`. */
  summary?: { collection: string; scope?: 'household' | 'user'; description?: string }
  /** At most 10; they run on the server, so the add-on reacts when nobody has a page open. */
  triggers?: AddonTrigger[]
  /** What the add-on announces and listens to on the bus; the installer consents to it. */
  events?: AddonEvents
}

export type ToolAction = 'add' | 'list' | 'get' | 'update' | 'delete' | 'script'
export type ToolFieldType = 'string' | 'integer' | 'number' | 'boolean'

/** One field of an event's data or of a tool's output, at most 3 levels deep. */
export interface DataField {
  type: ToolFieldType | 'object' | 'array'
  description?: string
  /** The fields of an object. */
  properties?: Record<string, DataField>
  /** What an array holds. */
  items?: DataField
}

export interface AddonTool {
  name: string
  description: string
  /** Not for script tools: they reach data through ctx. */
  collection?: string
  /** script runs tools/{name}.js on the server with a ToolContext (docs/homemix.md, "JARVIS"). */
  action: ToolAction
  scope?: 'household' | 'user'
  /** A script that only reads: JARVIS calls it without asking, and its writes fail. */
  readOnly?: boolean
  /** Only for add, update and script. */
  fields?: Record<string, { type: ToolFieldType; description?: string; required?: boolean; default?: unknown }>
  /** What the tool answers with (an entry, or what a script returns), for automations. */
  output?: Record<string, DataField>
  permission?: string
  /** What JARVIS says after a change; {key} and {field} are filled in. */
  answer?: string
}

export const RESERVED_IDS = ['households', 'accounts', 'jarvis', 'homemix', 'notifications', 'auth', 'devices']
export const CAPABILITIES: Capability[] = ['storage.household', 'storage.user', 'household.members', 'notify', 'devices', 'devices.control']
export const ALLOWED_EXTENSIONS = ['.html', '.js', '.mjs', '.css', '.json', '.svg', '.png', '.webp', '.woff2', '.md']
export const MAX_FILES = 500
export const MAX_UNPACKED_BYTES = 25 * 1024 * 1024

const id = /^[a-z][a-z0-9-]{1,30}$/
const name = /^[a-z][a-z0-9._-]{0,63}$/
const version = /^\d{1,5}\.\d{1,5}\.\d{1,5}(-[0-9A-Za-z.-]{1,32})?$/
const path = /^[A-Za-z0-9._/-]{0,200}$/
const roles = ['Guest', 'Member', 'Admin', 'Owner']
const toolName = /^[a-z][a-z0-9_]{0,39}$/
const fieldName = /^[a-z][A-Za-z0-9_]{0,39}$/
const actions = ['add', 'list', 'get', 'update', 'delete', 'script']
const fieldTypes = ['string', 'integer', 'number', 'boolean']
const collection = /^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$/

/** Every problem with a homemix.json, as the server reports them; empty when it is valid. */
export function checkManifest(json: unknown): string[] {
  const m = json as Partial<HomeMixManifest> & Record<string, unknown>
  const problems: string[] = []
  if (!m || typeof m !== 'object') return ['homemix.json must be a JSON object.']
  if (m.homemixVersion !== 1) problems.push('homemixVersion must be 1.')
  if (typeof m.id !== 'string' || !id.test(m.id))
    problems.push("id must be 2-31 characters: lowercase letters, digits and '-', starting with a letter.")
  else if (RESERVED_IDS.includes(m.id)) problems.push(`id '${m.id}' is reserved.`)
  if (typeof m.version !== 'string' || !version.test(m.version)) problems.push('version must look like 1.0.0.')
  if (typeof m.requires?.homeApps !== 'string' || !version.test(m.requires.homeApps))
    problems.push('requires.homeApps must be a version such as 2.3.0.')
  text(m.name, 'name', true, problems)
  text(m.description, 'description', false, problems)
  if (m.icon !== undefined && (typeof m.icon !== 'string' || !m.icon.startsWith('pi-')))
    problems.push('icon must be a PrimeIcons name such as pi-stopwatch.')
  if (
    m.targets !== undefined &&
    (!Array.isArray(m.targets) || !m.targets.length || m.targets.some((t) => t !== 'Household' && t !== 'User'))
  )
    problems.push('targets must name at least one of Household, User (or be left out for both).')
  htmlPath(m.entry, 'entry', true, problems)
  for (const page of m.pages ?? []) {
    if (typeof page.path !== 'string' || !path.test(page.path) || page.path.includes('..'))
      problems.push(`pages: '${page.path}' is not a valid page path.`)
    text(page.title, `pages['${page.path}'].title`, true, problems)
  }
  for (const widget of m.widgets ?? []) {
    if (typeof widget.id !== 'string' || !name.test(widget.id))
      problems.push(`widgets: '${widget.id}' is not a valid widget id.`)
    text(widget.title, `widgets['${widget.id}'].title`, true, problems)
    if (widget.size && !['Small', 'Medium', 'Large'].includes(widget.size))
      problems.push(`widgets['${widget.id}'].size must be Small, Medium or Large.`)
    for (const size of widget.sizes ?? [])
      if (!['Small', 'Medium', 'Large'].includes(size))
        problems.push(`widgets['${widget.id}'].sizes: '${size}' must be Small, Medium or Large.`)
    if (widget.sizes && !widget.sizes.includes(widget.size ?? 'Medium'))
      problems.push(`widgets['${widget.id}'].sizes must include size.`)
    for (const place of widget.places ?? [])
      if (!['Household', 'Wall', 'Account'].includes(place))
        problems.push(`widgets['${widget.id}'].places: '${place}' must be Household, Wall or Account.`)
    htmlPath(widget.entry, `widgets['${widget.id}'].entry`, false, problems)
    checkDevices(widget, m, problems)
  }
  for (const c of m.capabilities ?? [])
    if (!CAPABILITIES.includes(c)) problems.push(`capabilities: '${c}' is not a capability the bridge offers.`)
  for (const origin of m.network ?? [])
    if (!isHttpsOrigin(origin))
      problems.push(
        `network: '${origin}' must be an https origin without a path or wildcards, e.g. https://api.open-meteo.com.`,
      )
  for (const p of m.permissions ?? []) {
    if (typeof p.id !== 'string' || !name.test(p.id))
      problems.push(`permissions: '${p.id}' is not a valid permission id.`)
    if (!roles.includes(p.minRole))
      problems.push(`permissions['${p.id}'].minRole must be Guest, Member, Admin or Owner.`)
  }
  if (m.capabilities?.includes('devices.control') && !m.capabilities.includes('devices'))
    problems.push('capabilities: devices.control needs devices as well.')
  checkTools(m, problems)
  checkEvents(m, problems)
  checkTriggers(m, problems)
  return problems
}

const capabilityName = /^([a-z][a-z0-9_]{0,29}|[a-z0-9][a-z0-9-]{0,29}\/[a-z][a-z0-9_-]{0,29})$/
const roleName = /^[a-z][a-z0-9_]{0,39}$/
const modelName = /^[A-Za-z0-9][A-Za-z0-9._/-]{0,99}$/

function checkDevices(widget: NonNullable<HomeMixManifest['widgets']>[number], m: Partial<HomeMixManifest>, problems: string[]) {
  if (widget.devices === undefined) return
  const at = `widgets['${widget.id}'].devices`
  if (!Array.isArray(widget.devices)) return void problems.push(`${at} must be an array.`)
  if (widget.devices.length && !m.capabilities?.includes('devices'))
    problems.push('widgets: matching devices needs the capability devices.')
  if (widget.devices.length > 8) problems.push(`${at}: at most 8 entries.`)
  for (const rule of widget.devices) {
    if (rule.capability !== undefined && !(typeof rule.capability === 'string' && capabilityName.test(rule.capability)))
      problems.push(`${at}: capability must be a capability name such as weather or qwerex56/akwarium.`)
    if (rule.role !== undefined && !(typeof rule.role === 'string' && roleName.test(rule.role)))
      problems.push(`${at}: role must be a role such as weather_station.`)
    if (rule.model !== undefined && !(typeof rule.model === 'string' && modelName.test(rule.model)))
      problems.push(`${at}: model must be a model such as qwerex56/fotel-v1.`)
    if (rule.pick !== undefined && rule.pick !== 'manual') problems.push(`${at}: pick may only be "manual".`)
    if (rule.capability === undefined && rule.role === undefined && rule.model === undefined)
      problems.push(`${at}: every entry needs a capability, a role or a model.`)
  }
}

const eventType = /^[a-z][a-z0-9_.]{0,63}$/
const listened = /^[a-z][a-z0-9-]{1,30}:[a-z][A-Za-z0-9_.]{0,127}$/

/** Described data: fields by name, objects and arrays at most 3 levels deep. */
function checkData(data: Record<string, DataField>, at: string, problems: string[], depth = 1) {
  const check = (spec: DataField | undefined, where: string) => {
    if (spec?.type === 'object') {
      if (spec.properties === undefined) return
      if (depth >= 3) return void problems.push(`${where}: data goes at most 3 levels deep.`)
      checkData(spec.properties, where, problems, depth + 1)
    } else if (spec?.type === 'array') {
      if (spec.items !== undefined) check(spec.items, `${where}.items`)
    } else if (!spec || !fieldTypes.includes(spec.type))
      problems.push(`${where} needs a type: string, integer, number, boolean, object or array.`)
  }
  for (const [field, spec] of Object.entries(data)) {
    if (!fieldName.test(field)) problems.push(`${at}.${field} needs a type: string, integer, number, boolean, object or array.`)
    else check(spec, `${at}.${field}`)
  }
}

function checkEvents(m: Partial<HomeMixManifest>, problems: string[]) {
  if (m.events === undefined) return
  if (!m.events || typeof m.events !== 'object' || Array.isArray(m.events)) return void problems.push('events must be an object.')
  const list = <T>(value: T[] | undefined, at: string): T[] => {
    if (value === undefined) return []
    if (Array.isArray(value) && value.length <= 20) return value
    problems.push(`events.${at} must be an array of at most 20.`)
    return []
  }
  const types = new Set<string>()
  list(m.events.publishes, 'publishes').forEach((e, i) => {
    const at = `events.publishes[${i}]`
    if (!e || typeof e !== 'object') return void problems.push(`${at} must be an object.`)
    if (typeof e.type !== 'string' || !eventType.test(e.type))
      return void problems.push(`${at}.type must be a name of lowercase letters, digits, '.' and '_'.`)
    if (types.has(e.type)) problems.push('events.publishes: every type must be different.')
    types.add(e.type)
    text(e.title, `${at}.title`, true, problems)
    if (e.data === undefined) return
    if (!e.data || typeof e.data !== 'object' || Array.isArray(e.data)) return void problems.push(`${at}.data must be an object of fields.`)
    checkData(e.data, `${at}.data`, problems)
  })
  for (const entry of list(m.events.listens, 'listens'))
    if (typeof entry !== 'string' || !listened.test(entry))
      problems.push('events.listens: each must be "source:type", e.g. devices:device.event.button.')
}

const fieldName2 = /^[A-Za-z][A-Za-z0-9_.]{0,60}$/

function checkTriggers(m: Partial<HomeMixManifest>, problems: string[]) {
  if (m.triggers === undefined) return
  if (!Array.isArray(m.triggers)) return void problems.push('triggers must be an array.')
  if (m.triggers.some((t) => t?.on !== 'bus') && !m.capabilities?.includes('devices'))
    problems.push('triggers: reacting to devices needs the capability devices.')
  if (m.triggers.length > 10) problems.push('triggers: at most 10.')
  const ids = new Set<string>()
  m.triggers.forEach((t, i) => {
    const at = `triggers[${i}]`
    if (!t || typeof t !== 'object') return void problems.push(`${at} must be an object.`)
    if (t.on !== 'state' && t.on !== 'event' && t.on !== 'bus') problems.push(`${at}.on must be "state", "event" or "bus".`)
    const pattern = (value: unknown, name: string, re: RegExp, what: string) => {
      if (value !== undefined && !(typeof value === 'string' && re.test(value))) problems.push(`${at}.${name} must be ${what}.`)
    }
    pattern(t.capability, 'capability', capabilityName, 'a capability name such as weather or qwerex56/akwarium')
    pattern(t.role, 'role', roleName, 'a role such as weather_station')
    pattern(t.model, 'model', modelName, 'a model such as qwerex56/fotel-v1')
    if (t.on === 'bus') {
      if ([t.capability, t.role, t.model, t.field, t.name].some((v) => v !== undefined))
        problems.push(`${at}: a "bus" trigger takes source and type only, no device matching.`)
      if (!t.source || !t.type || !Array.isArray(m.events?.listens) || !m.events.listens.includes(`${t.source}:${t.type}`))
        problems.push(`${at}: a "bus" trigger needs a source and a type listed in events.listens as "source:type".`)
    } else if (t.source !== undefined || t.type !== undefined) problems.push(`${at}.source and .type are for "bus" triggers.`)
    if (t.on !== 'bus' && t.capability === undefined && t.role === undefined && t.model === undefined)
      problems.push(`${at}: needs a capability, a role or a model, like a widget's devices.`)
    pattern(t.field, 'field', fieldName2, "a state value's name such as temperature")
    pattern(t.name, 'name', fieldName2, "an event's name such as pressed")
    if (t.on === 'event' && t.field !== undefined) problems.push(`${at}.field is for "state" triggers; an event trigger takes name.`)
    if (t.on === 'state' && t.name !== undefined) problems.push(`${at}.name is for "event" triggers; a state trigger takes field.`)
    const script = t.script
    const scriptOk =
      typeof script === 'string' && path.test(script) && !script.includes('..') &&
      script.startsWith('triggers/') && script.endsWith('.js') && script.length > 12
    if (!scriptOk) problems.push(`${at}.script must be a path to a .js file under triggers/ in the package, e.g. triggers/cold.js.`)
    const id = t.id ?? (scriptOk ? script.slice(script.lastIndexOf('/') + 1, -3) : undefined)
    if (id === undefined || !name.test(id))
      problems.push(`${at}.id must be a name of lowercase letters, digits, '.', '_' and '-' (it defaults to the script's file name).`)
    else if (ids.has(id)) problems.push(`${at}: the id '${id}' is used twice; give each trigger its own id or script.`)
    else ids.add(id)
  })
}

function checkTools(m: Partial<HomeMixManifest>, problems: string[]) {
  if ((m.tools?.length || m.summary) && m.jarvis !== true)
    problems.push('tools and summary are for JARVIS: set jarvis to true.')
  if ((m.tools?.length ?? 0) > 40) problems.push('tools: at most 40.')
  const scope = (s: unknown, at: string) => {
    if (s !== undefined && s !== 'household' && s !== 'user') problems.push(`${at}.scope must be household or user.`)
    else if (!m.capabilities?.includes(`storage.${s ?? 'household'}` as Capability))
      problems.push(`${at}.scope ${s ?? 'household'} needs the capability storage.${s ?? 'household'}.`)
  }
  for (const tool of m.tools ?? []) {
    const at = `tools['${tool.name}']`
    if (typeof tool.name !== 'string' || !toolName.test(tool.name) || tool.name === 'summary')
      problems.push(`${at}.name must be 1-40 characters: lowercase letters, digits and '_', starting with a letter, not 'summary'.`)
    else if (`${m.id}_${tool.name}`.length > 64) problems.push(`${at}.name: '${m.id}_${tool.name}' is longer than 64 characters.`)
    if (typeof tool.description !== 'string' || !tool.description.trim() || tool.description.length > 500)
      problems.push(`${at}.description is required, at most 500 characters: JARVIS picks tools by it.`)
    if (!actions.includes(tool.action)) problems.push(`${at}.action must be add, list, get, update, delete or script.`)
    const script = tool.action === 'script'
    if (!script && (typeof tool.collection !== 'string' || !collection.test(tool.collection)))
      problems.push(`${at}.collection must be a collection name.`)
    if (!script) scope(tool.scope, at)
    if (tool.readOnly !== undefined && !script)
      problems.push(`${at}.readOnly is for script tools; the others say it by their action.`)
    if (tool.output !== undefined) checkData(tool.output, `${at}.output`, problems)
    const fields = Object.entries(tool.fields ?? {})
    if (fields.length && tool.action !== 'add' && tool.action !== 'update' && !script)
      problems.push(`${at}.fields: only add, update and script tools take fields.`)
    if (fields.length > 20) problems.push(`${at}.fields: at most 20.`)
    for (const [field, spec] of fields) {
      if (!fieldName.test(field) || field === 'key' || field === 'household')
        problems.push(`${at}.fields.${field}: a field name is 1-40 letters, digits and '_', starting with a lowercase letter, not key or household.`)
      if (!fieldTypes.includes(spec?.type)) problems.push(`${at}.fields.${field}.type must be string, integer, number or boolean.`)
    }
    if (tool.permission !== undefined && !m.permissions?.some((p) => p.id === tool.permission))
      problems.push(`${at}.permission: '${tool.permission}' is not in permissions.`)
    if (tool.answer !== undefined && (typeof tool.answer !== 'string' || tool.answer.length > 300))
      problems.push(`${at}.answer: at most 300 characters.`)
  }
  if (m.summary) {
    if (typeof m.summary.collection !== 'string' || !collection.test(m.summary.collection))
      problems.push('summary.collection must be a collection name.')
    scope(m.summary.scope, 'summary')
  }
}

/** Every problem with the files of a package; paths relative to its root, with sizes. */
export function checkFiles(files: { path: string; size: number }[], manifest: HomeMixManifest): string[] {
  const problems: string[] = []
  if (files.length > MAX_FILES) problems.push(`A package may hold at most ${MAX_FILES} files.`)
  if (files.reduce((sum, f) => sum + f.size, 0) > MAX_UNPACKED_BYTES)
    problems.push('Unpacked, a package may have at most 25 MB.')
  for (const f of files) {
    if (!isSafePath(f.path))
      problems.push(`'${f.path}' is not allowed: no absolute paths, '..', backslashes or hidden files.`)
    else if (!ALLOWED_EXTENSIONS.includes(f.path.slice(f.path.lastIndexOf('.')).toLowerCase()))
      problems.push(`'${f.path}' is not allowed: only ${ALLOWED_EXTENSIONS.join(', ')} files.`)
  }
  const paths = new Set(files.map((f) => f.path))
  const scripts = [
    ...(manifest.tools ?? []).filter((t) => t.action === 'script').map((t) => `tools/${t.name}.js`),
    ...(manifest.triggers ?? []).map((t) => t.script),
  ]
  for (const entry of new Set([manifest.entry, ...(manifest.widgets ?? []).map((w) => w.entry), ...scripts].filter(Boolean)))
    if (!paths.has(entry!)) problems.push(`'${entry}' is named in homemix.json but is not in the package.`)
  return problems
}

export function isSafePath(p: string) {
  return (
    !!p &&
    p.length <= 200 &&
    !p.startsWith('/') &&
    !p.includes('\\') &&
    !p.includes(':') &&
    p.split('/').every((s) => s.length > 0 && s !== '..' && s !== '.' && !s.startsWith('.'))
  )
}

function text(value: unknown, field: string, required: boolean, problems: string[]) {
  if (value === undefined) {
    if (required) problems.push(`${field} is required.`)
    return
  }
  const t = value as LocalizedText
  if (
    typeof t?.pl !== 'string' ||
    !t.pl.trim() ||
    t.pl.length > 200 ||
    (t.en !== undefined && (typeof t.en !== 'string' || t.en.length > 200))
  )
    problems.push(`${field} needs a Polish text (pl) of at most 200 characters, and optionally en.`)
}

function htmlPath(value: unknown, field: string, required: boolean, problems: string[]) {
  if (value === undefined || value === '') {
    if (required) problems.push(`${field} is required.`)
    return
  }
  const p = value as string
  if (typeof p !== 'string' || !path.test(p) || p.startsWith('/') || p.includes('..') || !p.endsWith('.html'))
    problems.push(`${field} must be a relative path to an .html file in the package.`)
}

function isHttpsOrigin(origin: string) {
  if (typeof origin !== 'string' || origin.includes('*')) return false
  try {
    const url = new URL(origin)
    return (
      url.protocol === 'https:' &&
      !url.username &&
      !url.password &&
      url.pathname === '/' &&
      !url.search &&
      !url.hash &&
      origin.replace(/\/$/, '').toLowerCase() === url.origin.toLowerCase()
    )
  } catch {
    return false
  }
}
