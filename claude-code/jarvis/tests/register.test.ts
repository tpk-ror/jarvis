import type { On, TurnStepChunk } from 'claude-code'
import type { Engine } from 'claude-code/testing'
import { expect, mock, test } from 'claude-code/testing'
import { SPOKEN_REPLY } from '../hooks/register'

type ToolUse = { name: string; input: unknown }
type Post = { url: string; authorization: string | undefined; body: Record<string, unknown> }

/** Stands in for Jarvis and the engine, and keeps what the mod sent. */
function world(on: On, options: { isDictated: boolean; isInCall?: boolean; isKept?: boolean; isReadAloud?: boolean; isRunning?: boolean; root?: string; toolUses?: ToolUse[][] }) {
  const posts: Post[] = []
  const contexts: (readonly string[] | undefined)[] = []

  mock.env(on, { APPDATA: 'C:\\data', LOCALAPPDATA: 'C:\\local' })
  on('process.hookEnv', () => ({ value: { CLAUDE_PID: '42', CLAUDE_PLUGIN_ROOT: options.root ?? 'C:\\project\\claude-code\\jarvis' } }))
  on('session.id', () => ({ value: 's1' }))
  on('session.cwd', () => ({ value: 'C:\\work' }))
  on('fs.read', (_, e) => {
    if (options.isRunning === false) throw new Error('no such file')
    expect(e.path).toBe('C:\\data\\Jarvis\\link.json')
    return { value: JSON.stringify({ url: 'http://localhost:5000/', token: 'secret' }) }
  })
  on('http.fetch', (_, e) => {
    const body = JSON.parse(String(e.init?.body))
    posts.push({ url: e.url, authorization: e.init?.headers?.authorization, body })
    const isDictated = body.type === 'prompt' && options.isDictated
    const isSpoken = isDictated || (body.type === 'turn' && options.isInCall === true)
    return { value: { status: 200, ok: true, headers: {}, text: JSON.stringify({ isSpoken, isReadAloud: isDictated && options.isReadAloud !== false, isKept: options.isKept, state: 'Hidden' }) } }
  })
  on('prompt.submit', (_, e) => {
    contexts.push(e.context)
    return { text: e.text, context: e.context }
  })
  on('turn.start', (_, e) => ({ turnId: e.turnId }))
  on('session.state', (_, e) => ({ status: e.status }))
  on('turn.complete', (_, e) => ({ text: e.answer }))
  on('turn.step', async function* (_, e) {
    yield { kind: 'thinking', index: 0, text: 'hmm' }
    yield { kind: 'text', index: 1, text: 'Hello ' }
    yield { kind: 'text', index: 1, text: 'there.' }
    yield { kind: 'text', index: 2, text: 'Bye.' }
    return { turnId: e.turnId, index: e.index, answer: 'Hello there.Bye.', toolUses: options.toolUses?.[e.index] ?? [], stopReason: 'end_turn', usage: null }
  })
  return { posts, contexts, types: () => posts.map(p => p.body.type) }
}

async function runTurn($: Engine, text: string, agentId?: string) {
  if (agentId === undefined) await $.prompt.submit({ text, wait: false, origin: { kind: 'composer' } })
  await $.turn.start({ text, turnId: 't1', agentId })
  await $.session.state({ status: 'waiting', waitingFor: 'permission prompt' })
  const chunks: TurnStepChunk[] = []
  const step = $.turn.step({ turnId: 't1', index: 0, model: 'm', messageCount: 1, agentId } as Parameters<Engine['turn']['step']>[0])
  for await (const chunk of step) chunks.push(chunk)
  await $.turn.complete({ answer: 'Hello there.Bye.', durationMs: 1, isAborted: false, turnId: 't1', reason: 'answer', agentId })
  return chunks
}

test('a dictated prompt is followed to the end, in order', async ($, on) => {
  const { posts, contexts, types } = world(on, { isDictated: true })
  const chunks = await runTurn($, 'what time is it')

  expect(posts[0]).toEqual({
    url: 'http://localhost:5000/',
    authorization: 'Bearer secret',
    body: { session: 's1', process: 42, type: 'prompt' },
  })
  expect(contexts[0]).toEqual([SPOKEN_REPLY])
  expect(types()[1]).toBe('start')
  expect(posts[2]?.body.status).toBe('waiting')
  expect(types().at(-1)).toBe('done')

  const spoken = posts.filter(p => p.body.type === 'text').map(p => p.body.text).join('')
  expect(spoken).toBe('Hello there.\n\nBye.\n\n')
  // The reply on screen is untouched.
  expect(chunks.map(c => (c.kind === 'text' ? c.text : c.kind))).toEqual(['thinking', 'Hello ', 'there.', 'Bye.'])
})

test('a typed prompt sends nothing but the questions whether it was spoken', async ($, on) => {
  const { contexts, types } = world(on, { isDictated: false })
  await runTurn($, 'typed')
  expect(types()).toEqual(['prompt', 'turn'])
  expect(contexts[0]).toBe(undefined)
})

test('with reading aloud off, only the status is followed', async ($, on) => {
  const { contexts, types } = world(on, { isDictated: true, isReadAloud: false })
  await runTurn($, 'hello')
  expect(types()).toEqual(['prompt', 'start', 'status', 'done'])
  expect(contexts[0]).toBe(undefined)
})

test('a turn of a voice call is followed, but not read aloud', async ($, on) => {
  const { posts, types } = world(on, { isDictated: false, isInCall: true })
  // What is said on a call starts a turn without passing through the prompt box.
  await $.turn.start({ text: 'what did we build', turnId: 't1' })
  await $.session.state({ status: 'busy' })
  await $.turn.complete({ answer: 'Jarvis.', durationMs: 1, isAborted: false, turnId: 't1', reason: 'answer' })
  expect(types()).toEqual(['turn', 'status', 'done'])
  expect(posts[0]?.body).toEqual({ session: 's1', process: 42, type: 'turn', jobs: 1, folder: 'C:\\work', isKept: false })

  // The next one is asked about again, as the call may be over by then.
  await $.turn.start({ text: 'and now', turnId: 't2' })
  await $.turn.complete({ answer: 'Nothing.', durationMs: 1, isAborted: false, turnId: 't2', reason: 'answer' })
  expect(types().slice(3)).toEqual(['turn', 'done'])
})

test('once Jarvis says the call is over, the rings are not asked for again', async ($, on) => {
  const options = { isDictated: false, isInCall: true, isKept: true }
  const { posts } = world(on, options)
  const turn = async (turnId: string) => {
    await $.turn.start({ text: 'go', turnId })
    await $.turn.complete({ answer: 'ok', durationMs: 1, isAborted: false, turnId, reason: 'answer' })
  }
  await turn('t1') // Jarvis opened this session.
  options.isInCall = options.isKept = false // You hang up.
  await turn('t2')
  await turn('t3')
  expect(posts.filter(p => p.body.type === 'turn').map(p => p.body.isKept)).toEqual([false, true, false])
})

test('each thing being worked on is counted', async ($, on) => {
  const { posts } = world(on, {
    isDictated: false,
    isInCall: true,
    toolUses: [
      [{ name: 'Read', input: {} }, { name: 'Grep', input: {} }, { name: 'Bash', input: { run_in_background: true } }],
      [{ name: 'Agent', input: { prompt: 'look' } }],
    ],
  })
  const counts = () => posts.filter(p => 'jobs' in p.body).map(p => [p.body.type, p.body.jobs])
  const step = async (index: number) => {
    const args = { turnId: 't1', index, model: 'm', messageCount: 1 } as Parameters<Engine['turn']['step']>[0]
    for await (const _ of $.turn.step(args));
  }

  await $.turn.start({ text: 'fix both', turnId: 't1' })
  await step(0) // Two side by side, and one left running.
  await step(1) // Those two are done; an agent starts.
  await $.prompt.submit({ text: 'and this', wait: false, turnId: 't1', origin: { kind: 'unclassified' } })
  await step(2)
  await $.prompt.submit({ text: 'done', wait: false, turnId: 't1', origin: { kind: 'task-notification' } })
  await $.turn.complete({ answer: 'ok', durationMs: 1, isAborted: false, turnId: 't1', reason: 'answer' })
  expect(counts()).toEqual([['turn', 1], ['jobs', 3], ['jobs', 2], ['jobs', 3], ['jobs', 4], ['jobs', 3], ['done', 1]])
})

test('a background job that ended is taken off once', async ($, on) => {
  const { posts } = world(on, { isDictated: false, isInCall: true })
  on('classic.Stop', () => ({}))
  const turn = async (turnId: string, ...left: string[]) => {
    await $.turn.start({ text: 'go', turnId })
    const background_tasks = left.map(id => ({ id, type: 'shell', status: 'running', description: '' }))
    await $.classic.Stop({ hook_event_name: 'Stop', stop_hook_active: false, background_tasks } as unknown as Parameters<Engine['classic']['Stop']>[0])
    await $.turn.complete({ answer: 'ok', durationMs: 1, isAborted: false, turnId, reason: 'answer' })
  }
  const ended = (id: string) =>
    $.prompt.submit({ text: `<task-notification>\n<task-id>${id}</task-id>`, wait: false, origin: { kind: 'task-notification' } })

  await turn('t1', 'slow') // "quick" ended during the turn, but its notice comes after it.
  await ended('quick')
  await turn('t2', 'slow')
  await ended('slow')
  await turn('t3')
  expect(posts.map(p => [p.body.type, p.body.jobs])).toEqual([['turn', 1], ['done', 1], ['turn', 2], ['done', 1], ['turn', 1], ['done', 0]])
})

for (const { isRunning, app } of [
  { isRunning: true, app: 'C:\\project\\Jarvis.App.exe' },
  { isRunning: false, app: 'C:\\project\\Jarvis.App.exe' },
  { isRunning: false, app: 'C:\\project\\dist\\Jarvis.App.exe' },
  { isRunning: false, app: 'C:\\local\\Programs\\Jarvis\\Jarvis.App.exe' },
])
  test(`/jarvis starts a call${isRunning ? '' : `, and ${app} when it is closed`}`, async ($, on) => {
    on('fs.exists', (_, e) => ({ value: e.path === app }))
    const { posts } = world(on, { isDictated: false, isRunning })
    const clock = mock.clock(on)
    const commands: string[] = []
    const started: (readonly string[])[] = []
    on('session.start', (_, e) => ({ cwd: e.cwd }))
    on('command.register', (_, e) => ({ value: { command: e.name } }))
    on('command.run', (_, e) => {
      commands.push(`/${e.command} ${e.args}`)
      return { text: '' }
    })
    on('process.run', (_, e) => {
      started.push(e.argv)
      // As Explorer answers, also when it worked.
      return { value: { exitCode: 1, stdout: '', stderr: '', isStdoutTruncated: false, isStderrTruncated: false } }
    })

    const type = async (args: string) => {
      await $.command.run({ command: 'jarvis', args } as Parameters<Engine['command']['run']>[0])
      await clock.advance(100) // The call follows once the command is over.
    }
    await $.session.start({ cwd: 'C:\\work', surface: 'terminal', isInteractive: true })
    await type('')
    expect(commands).toEqual(['/voice call'])
    expect(started).toEqual(isRunning ? [] : [['explorer.exe', app]])

    await type(' Hangup ')
    expect(commands).toEqual(['/voice call', '/voice hangup'])
    expect(started.length).toBe(isRunning ? 0 : 1)

    // The rings stay up for this session, also if Jarvis is restarted.
    expect(posts.map(p => p.body.type)).toEqual(isRunning ? ['keep'] : [])
    await $.turn.start({ text: 'hello', turnId: 't1' })
    await clock.settle()
    expect(posts.at(-1)?.body.isKept).toBe(isRunning ? true : undefined)
  })

test('without the app, /jarvis still starts a call and says how to get it', async ($, on) => {
  world(on, { isDictated: false, isRunning: false })
  const clock = mock.clock(on)
  const commands: string[] = []
  const started: (readonly string[])[] = []
  on('fs.exists', () => ({ value: false }))
  on('command.run', (_, e) => {
    commands.push(`/${e.command} ${e.args}`)
    return { text: '' }
  })
  on('process.run', (_, e) => {
    started.push(e.argv)
    return { value: { exitCode: 1, stdout: '', stderr: '', isStdoutTruncated: false, isStderrTruncated: false } }
  })
  const type = (args: string) => $.command.run({ command: 'jarvis', args } as Parameters<Engine['command']['run']>[0])

  expect((await type('')).text).toContain('/jarvis install')
  await clock.advance(100)
  expect(commands).toEqual(['/voice call'])
  expect(started).toEqual([])

  expect((await type('install')).text).toContain('Jarvis-Setup.exe')
  await clock.advance(100)
  expect(started).toEqual([['explorer.exe', 'https://github.com/tpk-ror/jarvis/releases/latest/download/Jarvis-Setup.exe']])
  expect(commands.length).toBe(1) // Installing does not start a call.
})

for (const root of ['C:\\claude-code\\jarvis', 'C:\\jarvis', ''])
  test(`with the add-on in "${root}", no program at the top of the drive is started`, async ($, on) => {
    world(on, { isDictated: false, isRunning: false, root })
    const clock = mock.clock(on)
    const looked: string[] = []
    const started: (readonly string[])[] = []
    on('fs.exists', (_, e) => {
      looked.push(e.path)
      return { value: true } // Someone put one wherever the add-on looks.
    })
    on('command.run', () => ({ text: '' }))
    on('process.run', (_, e) => {
      started.push(e.argv)
      return { value: { exitCode: 1, stdout: '', stderr: '', isStdoutTruncated: false, isStderrTruncated: false } }
    })
    await $.command.run({ command: 'jarvis', args: '' } as Parameters<Engine['command']['run']>[0])
    await clock.advance(100)
    expect(looked).toEqual(['C:\\local\\Programs\\Jarvis\\Jarvis.App.exe'])
    expect(started).toEqual([['explorer.exe', 'C:\\local\\Programs\\Jarvis\\Jarvis.App.exe']])
  })

test('a subagent is never read aloud', async ($, on) => {
  const { types } = world(on, { isDictated: true })
  await $.prompt.submit({ text: 'go', wait: false, origin: { kind: 'composer' } })
  await runTurn($, 'search', 'agent-1')
  expect(types().includes('text')).toBe(false)
  expect(types().includes('done')).toBe(false)
})

test('a prompt from a schedule or another session is not asked about', async ($, on) => {
  const { types } = world(on, { isDictated: true })
  await $.prompt.submit({ text: 'tick', wait: false, origin: { kind: 'scheduled-trigger' } })
  expect(types()).toEqual([])
})

test('Claude works as usual when Jarvis is closed', async ($, on) => {
  const { contexts, types } = world(on, { isDictated: true, isRunning: false })
  const chunks = await runTurn($, 'hello')
  expect(chunks.length).toBe(4)
  expect(types()).toEqual([])
  expect(contexts[0]).toBe(undefined)
})
