import type { On } from 'claude-code'
import type { Engine } from 'claude-code/testing'
import { expect, mock, test } from 'claude-code/testing'
import { drawRings, type Mood } from '../hooks/rings'

const PANE = {
  plugin: 'jarvis',
  component: 'Pane',
  requestId: 'jarvis',
  props: { title: 'Jarvis', isFocused: false, bodyColumns: 44, placement: 'dock', scroll: { offset: 0, bodyRows: 30 }, view: {} },
} as const

/** Stands in for a Claude Code on a PC without the Jarvis app. */
function world(on: On, options: { isStill?: boolean; refusal?: 'no room' | 'an error'; isWindows?: boolean } = {}) {
  const seen = { commands: [] as string[], opened: 0, closed: 0, frames: [] as string[], isOpen: false }
  mock.env(on, options.isWindows === false ? {} : { APPDATA: 'C:\\data', LOCALAPPDATA: 'C:\\local' })
  on('process.hookEnv', () => ({ value: { CLAUDE_PID: '42' } }))
  on('session.id', () => ({ value: 's1' }))
  on('session.cwd', () => ({ value: 'C:\\work' }))
  on('fs.read', () => {
    throw new Error('no such file')
  })
  on('fs.exists', () => ({ value: false }))
  on('settings.read', () => ({ value: { prefersReducedMotion: options.isStill === true } }))
  on('command.run', (_, e) => {
    seen.commands.push(`/${e.command} ${e.args}`)
    return { text: '' }
  })
  on('ui.panes', () => ({ value: seen.isOpen ? [{ id: 'jarvis', title: 'Jarvis', isShown: true, isFocused: false, isPlaced: true }] : [] }))
  on('ui.open', () => {
    if (options.refusal === 'no room') return { value: { isPlaced: false, reason: 'no room' } }
    if (options.refusal === 'an error') return { deny: 'not here' }
    seen.opened++
    seen.isOpen = true
    return { value: { isPlaced: true } }
  })
  on('ui.close', () => {
    seen.closed++
    seen.isOpen = false
    return { value: undefined }
  })
  on('ui.blit', (_, e) => {
    seen.frames.push('cells' in e ? String(e.cells) : '')
    return { value: {} }
  })
  on('prompt.submit', (_, e) => ({ text: e.text }))
  on('turn.start', (_, e) => ({ turnId: e.turnId }))
  on('session.state', (_, e) => ({ status: e.status }))
  on('turn.complete', (_, e) => ({ text: e.answer }))
  on('turn.step', async function* (_, e) {
    yield { kind: 'thinking', index: 0, text: 'hmm' }
    yield { kind: 'text', index: 1, text: 'Hello.' }
    return { turnId: e.turnId, index: e.index, answer: 'Hello.', toolUses: [], stopReason: 'end_turn', usage: null }
  })
  return seen
}

const type = ($: Engine, args: string) => $.command.run({ command: 'jarvis', args } as Parameters<Engine['command']['run']>[0])
const step = ($: Engine) => $.turn.step({ turnId: 't1', index: 0, model: 'm', messageCount: 1 } as Parameters<Engine['turn']['step']>[0])
const complete = ($: Engine) => $.turn.complete({ answer: 'Hello.', durationMs: 1, isAborted: false, turnId: 't1', reason: 'answer' })

test('without the app, /jarvis starts the call with the rings in a panel', async ($, on) => {
  const seen = world(on)
  const clock = mock.clock(on)
  const { text } = await type($, '')
  expect(text).toContain('in a panel')
  expect(text).toContain('/jarvis install')
  await clock.advance(100)
  expect(seen.commands).toEqual(['/voice call'])
  expect(seen.opened).toBe(1)
})

for (const refusal of ['no room', 'an error'] as const)
  test(`where a panel meets ${refusal}, the call starts all the same`, async ($, on) => {
    const seen = world(on, { refusal })
    const clock = mock.clock(on)
    expect((await type($, '')).text).not.toContain('panel')
    await clock.advance(100)
    expect(seen.commands).toEqual(['/voice call'])
  })

test('outside Windows the panel opens too, and nobody is sent to the app', async ($, on) => {
  const seen = world(on, { isWindows: false })
  mock.clock(on)
  expect((await type($, '')).text).not.toContain('install')
  expect(seen.opened).toBe(1)
})

test('/jarvis panel opens and closes the panel, without a call', async ($, on) => {
  const seen = world(on)
  const clock = mock.clock(on)
  await type($, 'panel')
  await type($, 'panel')
  await clock.advance(100)
  expect([seen.opened, seen.closed, seen.commands.length]).toEqual([1, 1, 0])
})

test('the panel closes when the call ends, and not at other notices', async ($, on) => {
  const seen = world(on)
  mock.clock(on)
  on('session.append', (_, e, next) => next(e))
  const notice = (text: string) =>
    $.session.append({ message: { type: 'system', name: 'informational', content: [{ type: 'text', text }] }, door: 'notice', origin: { kind: 'unclassified' }, uuid: 'u1' } as unknown as Parameters<Engine['session']['append']>[0])

  await notice('Call ended.') // No panel, so nothing to close.
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  await notice('Compacted.')
  expect(seen.closed).toBe(0)
  await notice('Call ended after a long silence.')
  expect(seen.closed).toBe(1)
  await ui.unmount()
})

test('the panel follows a typed turn, and moves only while Claude works', async ($, on) => {
  const seen = world(on)
  const clock = mock.clock(on)
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  const label = async () => (await ui.find({ type: 'Text' }))?.text
  expect(await label()).toBe('Ready')
  await clock.advance(1000)
  expect(seen.frames.length).toBe(0)

  await $.turn.start({ text: 'hello', turnId: 't1' })
  expect(await label()).toBe('Thinking')
  await clock.advance(1000)
  expect(seen.frames.length).toBeGreaterThan(8)
  expect(new Set(seen.frames).size).toBe(seen.frames.length)

  await $.session.state({ status: 'waiting', waitingFor: 'permission prompt' })
  expect(await label()).toBe('Waiting for your answer')
  await clock.advance(100)
  const still = seen.frames.length
  await clock.advance(1000)
  expect(seen.frames.length).toBe(still)

  await $.session.state({ status: 'busy' })
  const kinds: string[] = []
  for await (const chunk of step($)) kinds.push(chunk.kind)
  expect(kinds).toEqual(['thinking', 'text'])
  expect(await label()).toBe('Answering')

  await complete($)
  expect(await label()).toBe('Ready')
  await clock.advance(100)
  const ended = seen.frames.length
  await clock.advance(1000)
  expect(seen.frames.length).toBe(ended)
  await ui.unmount()
})

test('a panel opened in the middle of a turn shows that turn', async ($, on) => {
  world(on)
  mock.clock(on)
  await $.turn.start({ text: 'hello', turnId: 't1' })
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  expect((await ui.find({ type: 'Text' }))?.text).toBe('Thinking')
  await ui.unmount()
})

test('with animations turned off, the rings stand still', async ($, on) => {
  const seen = world(on, { isStill: true })
  const clock = mock.clock(on)
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  await $.turn.start({ text: 'hello', turnId: 't1' })
  expect((await ui.find({ type: 'Text' }))?.text).toBe('Thinking')
  await clock.advance(1000)
  expect(seen.frames.length).toBe(0)
  await ui.unmount()
})

test('a phone beside the terminal gets the words, and does not stop the rings', async ($, on) => {
  const seen = world(on)
  const clock = mock.clock(on)
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  const phone = await $.ui.mount({ ...PANE, surface: 'mobile' })
  await $.turn.start({ text: 'hello', turnId: 't1' })
  expect((await phone.find({ type: 'Text' }))?.text).toBe('Thinking')
  await clock.advance(1000)
  expect(seen.frames.length).toBeGreaterThan(8)
  await phone.unmount()
  await ui.unmount()
})

test('where the rings do not fit, the words remain', async ($, on) => {
  world(on)
  mock.clock(on)
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal', props: { ...PANE.props, scroll: { offset: 0, bodyRows: 4 } } })
  expect(await ui.find({ type: 'Raster' })).toBe(undefined)
  expect((await ui.find({ type: 'Text' }))?.text).toBe('Ready')
  await ui.unmount()
})

test('every cell can be drawn by a terminal, at each size', () => {
  for (const rows of [6, 12, 22])
    for (const mood of ['ready', 'thinking', 'answering', 'waiting'] satisfies Mood[]) {
      const bytes = Uint8Array.from(atob(drawRings(rows, mood, 4, 1.3)), c => c.charCodeAt(0))
      expect(bytes.length).toBe(rows * rows * 2 * 12)
      const view = new DataView(bytes.buffer)
      for (let i = 0; i < bytes.length; i += 12) {
        const glyph = view.getUint32(i, true)
        expect(glyph === 0x20 || glyph === 0x2580 || (glyph > 0x2800 && glyph <= 0x28ff)).toBe(true)
        expect(view.getUint32(i + 4, true) <= 0xffffff && view.getUint32(i + 8, true) <= 0xffffff).toBe(true)
      }
    }
})
