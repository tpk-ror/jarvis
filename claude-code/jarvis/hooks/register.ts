import type { EngineInterface, Register, TurnStepResult } from 'claude-code'
import { aboutName, chooseName, chosenName, NAME_TOOL } from './name'
import { closePanel, drawPanel, isPanelUp, openPanel, PANEL, panelClosed, show, togglePanel } from './panel'

/** What Jarvis is told. It matches LinkEvent in Jarvis's LinkServer.cs. */
type Report =
  | { type: 'prompt' | 'look' | 'keep' }
  | { type: 'start' | 'jobs'; jobs: number }
  | { type: 'turn'; jobs: number; folder: string; isKept: boolean }
  | { type: 'status'; status: 'busy' | 'waiting' }
  | { type: 'text'; text: string }
  | { type: 'done'; isAborted: boolean; jobs: number }
  | { type: 'end'; session: string }

/** Sent to Claude beside a dictated prompt, so the reply suits being heard. */
export const SPOKEN_REPLY = `The person dictated this prompt, and the text of your reply is read aloud to them as it streams. Write it to be heard: a few short, plain, conversational sentences with the answer first. Leave out tables, code, headings, lists, file paths and links unless they ask for them; when details matter, say where they are or offer them. Before a tool call that may take a while, say in a few words what you are doing.`

const SETUP = 'https://github.com/tpk-ror/jarvis/releases/latest/download/Jarvis-Setup.exe'

let process = 0
let isSpoken = false // The turn under way answers a dictated prompt or is part of a voice call.
let isKept = false // The rings stay up until the call ends or this Claude Code closes.
let isReadAloud = false // Jarvis will read that answer aloud.
let dictated: string | undefined // A dictated prompt whose own turn has not started yet.
let unsent = '' // Reply text waiting its turn in the queue.
let queue = Promise.resolve()

// What Claude is working on, for a ring each.
let requests = 1 // What you asked for that this turn is dealing with.
let tools = 0 // Tool calls running side by side.
let running = new Set<string>() // Commands and agents in the background when the last turn ended, by id.
let started = 0 // Those this turn added, whose ids are not known yet.
let told = 0 // The count Jarvis has.
const background = () => running.size + started
const jobs = () => Math.max(requests, tools) + background()

// What the panel shows. Unlike Jarvis it follows every turn, spoken or typed.
let isInTurn = false
let isAnswering = false
let isWaiting = false
function look($: EngineInterface): void {
  const mood = isWaiting ? 'waiting' : isAnswering ? 'answering' : isInTurn ? 'thinking' : 'ready'
  show($, mood, isInTurn ? jobs() : background())
}

/** Reports to Jarvis. Its answer says whether a prompt or turn was spoken, and if the reply will be read aloud. */
async function tell($: EngineInterface, report: Report): Promise<{ isSpoken?: boolean; isReadAloud?: boolean; isKept?: boolean; state?: string }> {
  try {
    const folder = await $.env.get('APPDATA')
    if (folder === undefined) return {}
    process ||= Number((await $.process.hookEnv()).CLAUDE_PID)
    const link = JSON.parse(await $.fs.read(`${folder}\\Jarvis\\link.json`))
    const reply = await $.http.fetch(link.url, {
      method: 'POST',
      headers: { authorization: `Bearer ${link.token}`, 'content-type': 'application/json' },
      body: JSON.stringify({ session: await $.session.id(), process, ...report }),
      timeoutMs: 1000,
    })
    return reply.ok ? JSON.parse(reply.text) : {}
  } catch {
    return {} // Jarvis is not running, which is fine.
  }
}

/**
 * Puts the rings up until the call ends or this Claude Code closes, and starts Jarvis for that if needed.
 * Returns false if the app is not on this PC; a call works without it, but shows no rings.
 */
async function open($: EngineInterface): Promise<boolean> {
  isKept = true
  if ((await tell($, { type: 'keep' })).state !== undefined) return true
  try {
    // The add-on is in claude-code/jarvis beside the installed app, or beside dist in the source.
    // One installed from GitHub is elsewhere, so look where the setup program puts the app too.
    const root = (await $.process.hookEnv()).CLAUDE_PLUGIN_ROOT ?? ''
    const parts = root.split(/[\\/]+/).filter(part => part !== '')
    // Not at the top of a drive, where someone else who uses this PC may have put a program.
    const home = parts.length > 3 ? parts.slice(0, -2).join('\\') : undefined
    const beside = home === undefined ? [] : [`${home}\\Jarvis.App.exe`, `${home}\\dist\\Jarvis.App.exe`]
    const local = await $.env.get('LOCALAPPDATA')
    const installed = local === undefined ? [] : [`${local}\\Programs\\Jarvis\\Jarvis.App.exe`]
    for (const app of [...beside, ...installed]) {
      if (!(await $.fs.exists(app))) continue
      // Explorer starts it as a double click would, apart from this session.
      await $.process.run(['explorer.exe', app])
      void $.clock.after(3000, () => tell($, { type: 'keep' })) // Once it has started.
      return true
    }
  } catch {
    // It cannot start here.
  }
  return false
}

/** Reports in order, without holding Claude up. */
function send($: EngineInterface, report: Report): void {
  queue = queue.then(async () => void (await tell($, report)))
}

/** Reports how many things Claude is working on, if that changed. */
function count($: EngineInterface): void {
  look($)
  queue = queue.then(async () => {
    if (!isSpoken || told === jobs()) return
    told = jobs()
    await tell($, { type: 'jobs', jobs: told })
  })
}

/** Counts the tool calls a step asked for. */
function startTools($: EngineInterface, uses: TurnStepResult['toolUses']): void {
  for (const { name, input } of uses) {
    const choice = (input as { run_in_background?: unknown } | null)?.run_in_background
    // Agents run in the background unless told not to; anything else only if told to.
    if (name === 'Agent' ? choice !== false : choice === true) started++
    else tools++
  }
  count($)
}

/** Sends reply text. Pieces that arrive while one is on its way go together in the next. */
function say($: EngineInterface, text: string): void {
  const isQueued = unsent !== ''
  unsent += text
  if (isQueued) return
  queue = queue.then(async () => {
    const text = unsent
    unsent = ''
    await tell($, { type: 'text', text })
  })
}

export const register: Register = on => {
  on('session.start', async ($, e, next) => {
    await $.command.register({
      name: 'jarvis',
      description: 'Talk to Claude: start a voice call, with the rings',
      argumentHint: '[name <what to call you> | panel | hangup | install]',
      isTerminalOnly: true,
    })
    await $.tool.register(NAME_TOOL)
    return next(e)
  })

  on('prompt.compose', async ($, e, next) => {
    const prompt = await next(e)
    const name = await chosenName($)
    if (name === undefined) return prompt
    return { sections: [...prompt.sections, { id: 'jarvis:name', text: aboutName(name), scope: 'session' }] }
  })

  // Ahead of the permission check: it changes only this add-on's own note, and on a call nobody looks at the terminal.
  on('tool.call', { tool: 'mcp__jarvis__set_name' }, async ($, e) => {
    const wish = (e as { name?: unknown }).name
    const { text, forClaude } = await chooseName($, typeof wish === 'string' ? wish : '')
    if (forClaude === undefined) return { deny: text }
    $.ui.toast(text) // Nobody was asked, so at least it does not happen unseen.
    return { result: `${text} ${forClaude}` }
  })

  on('command.run', { command: 'jarvis' }, async ($, e) => {
    const [, name] = /^name(?:\s+(.*))?$/is.exec(e.args.trim()) ?? []
    if (name !== undefined) {
      const { text, forClaude } = await chooseName($, /^reset$/i.test(name) ? '' : name)
      return { text, context: forClaude === undefined ? [] : [forClaude] }
    }
    const wish = e.args.trim().toLowerCase()
    if (wish === 'name') {
      const current = await chosenName($)
      const how = 'Change it with /jarvis name and the new name, or ask Claude.'
      return { text: current === undefined ? `You have not chosen a name. ${how}` : `Claude calls you ${current}. ${how} /jarvis name reset forgets it.` }
    }
    const isWindows = (await $.env.get('APPDATA')) !== undefined
    if (wish === 'install') {
      if (!isWindows) return { text: 'The Jarvis app runs on Windows only. /jarvis starts a call here too, with the rings in a panel.' }
      await $.process.run(['explorer.exe', SETUP]) // Opens the browser, with its usual checks.
      return { text: 'Your browser is fetching Jarvis-Setup.exe. Open it and press Install, then type /jarvis.' }
    }
    if (wish === 'panel') return { text: (await togglePanel($)) ? 'The rings are in the panel. /jarvis panel closes it.' : 'The panel is closed.' }
    const isLeaving = wish === 'hangup'
    const hasApp = isLeaving || (isWindows && (await open($)))
    const hasPanel = !hasApp && (await openPanel($))
    // One command cannot run another, so /voice follows once this one is over.
    void $.clock.after(50, async () => {
      try {
        await $.command.run({ command: 'voice', args: isLeaving ? 'hangup' : 'call' })
      } catch (error) {
        $.ui.toast(`/voice did not start: ${error}`)
      }
    })
    if (hasApp) return {}
    const start = hasPanel ? 'Starting the call, with the rings in a panel.' : 'Starting the call.'
    return { text: isWindows ? `${start} For rings that follow your voice, get the Jarvis app with /jarvis install.` : start }
  })

  on('prompt.submit', async ($, e, next) => {
    if (e.origin.kind === 'task-notification') {
      // One that ended before the last turn did is no longer in the list, so it is not taken off twice.
      const id = /<task-id>([^<]+)<\/task-id>/.exec(e.text)?.[1]
      if (!(id !== undefined && running.delete(id)) && e.turnId !== undefined) started = Math.max(0, started - 1)
      count($)
    } else if (e.turnId !== undefined && e.command === undefined) {
      requests++ // Asked while Claude is busy with something else.
      count($)
    }
    if (e.origin.kind !== 'composer' || e.command !== undefined) return next(e)
    const answer = await tell($, { type: 'prompt' })
    if (!answer.isSpoken) return next(e)
    isSpoken = true
    isReadAloud = answer.isReadAloud === true
    dictated = e.text
    if (!isReadAloud) return next(e)
    return next({ ...e, context: [...(e.context ?? []), SPOKEN_REPLY] })
  })

  on('turn.start', ($, e, next) => {
    if (e.agentId !== undefined) return next(e)
    ;[requests, tools] = [1, 0]
    ;[isInTurn, isAnswering] = [true, false]
    look($)
    if (dictated !== undefined && e.text === dictated) {
      // It may have waited behind another turn, whose end switched speaking off.
      isSpoken = true
      dictated = undefined
      told = jobs()
      send($, { type: 'start', jobs: told })
    } else if (!isSpoken) {
      // What is said on a voice call does not come from the prompt box, but Jarvis knows
      // which terminal is in a call. Ask without holding the turn up.
      queue = queue.then(async () => {
        told = jobs()
        const answer = await tell($, { type: 'turn', jobs: told, folder: await $.session.cwd(), isKept })
        // Jarvis may have opened this session itself, and knows when a call is over.
        if (answer.state !== undefined) isKept = answer.isKept === true
        if (answer.isSpoken) [isSpoken, isReadAloud] = [true, false]
      })
    }
    return next(e)
  })

  on('turn.step', async function* ($, e, next) {
    if (e.agentId !== undefined) return yield* next(e)
    tools = 0 // The last step's are done, or this one would not have begun.
    isAnswering = false
    count($)
    const isHeard = isSpoken && isReadAloud
    if (!isHeard && !isPanelUp()) {
      const result = yield* next(e)
      startTools($, result.toolUses)
      return result
    }
    const stream = next(e)
    let block: number | undefined
    for await (const chunk of stream) {
      if (chunk.kind === 'text') {
        if (isHeard) say($, block === undefined || block === chunk.index ? chunk.text : `\n\n${chunk.text}`)
        block = chunk.index
        isAnswering = true
        look($)
      }
      yield chunk
    }
    // What Claude says before using a tool should be heard now, not after it.
    if (isHeard && block !== undefined) say($, '\n\n')
    const result = await stream.result
    if (result.toolUses.length > 0) isAnswering = false
    startTools($, result.toolUses)
    return result
  })

  // Claude Code's own list, so a count that went wrong does not stay wrong.
  on('classic.Stop', ($, e, next) => {
    if (e.agent_id === undefined && e.background_tasks !== undefined) {
      running = new Set(e.background_tasks.map(task => task.id))
      started = 0
      look($)
    }
    return next(e)
  })

  on('session.state', ($, e, next) => {
    const status = e.status
    isWaiting = status === 'waiting'
    if (status === 'idle') [isInTurn, isAnswering] = [false, false]
    look($)
    // In the queue, because Jarvis may not have said yet whether this turn is part of a call.
    if (status !== 'idle') queue = queue.then(async () => void (isSpoken && (await tell($, { type: 'status', status }))))
    return next(e)
  })

  on('turn.complete', async ($, e, next) => {
    if (e.agentId !== undefined) return next(e)
    ;[isInTurn, isAnswering] = [false, false]
    look($)
    await queue // A short turn can end before Jarvis has said whether it is part of a call.
    if (isSpoken) {
      isSpoken = false
      told = background()
      send($, { type: 'done', isAborted: e.isAborted, jobs: told })
      await queue // The last words must reach Jarvis before this turn lets go.
    }
    return next(e)
  })

  // However a call ends, Claude Code says so in a notice; it has no event for it. The app hears it by itself.
  on('session.append', { door: 'notice' }, async ($, e, next) => {
    const isOver = e.message.content.some(block => block.type === 'text' && /^Call ended\b/.test(String(block.text)))
    if (isOver && isPanelUp()) void closePanel($)
    return next(e)
  })

  on('ui.render', { component: 'Pane', requestId: PANEL }, ($, e) => drawPanel($, e))

  on('ui.close', async ($, e, next) => {
    const closed = await next(e)
    if (e.id === PANEL) panelClosed()
    return closed
  })

  on('session.end', async ($, e, next) => {
    if (isSpoken) {
      isSpoken = false
      await tell($, { type: 'end', session: e.sessionId })
    }
    return next(e)
  })
}
