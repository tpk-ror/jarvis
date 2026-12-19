import type { EngineInterface, ToolSpec } from 'claude-code'

/** What Claude calls you, if you chose a name. It is kept on this computer, for every session. */
const KEY = 'name'

/** It goes into Claude's instructions, so it must look like a name: one line, not too long. */
const USABLE = /^[\p{L}\p{M}\p{N}][\p{L}\p{M}\p{N} .'’-]{0,39}$/u

/** What Claude uses when you ask, typed or aloud, to be called something else. */
export const NAME_TOOL: ToolSpec = {
  name: 'set_name',
  title: 'Change what Claude calls you',
  description: `Changes the name Claude calls the person by, in this and every later session. Use it only when the person themselves asks for it, typed or aloud ("call me Sam", "change my name to Sam"). Leave \`name\` out to go back to having no chosen name. A name said aloud may have been misheard, so afterwards tell them the name you saved.`,
  inputSchema: {
    type: 'object',
    properties: { name: { type: 'string', description: 'The new name as they want it written, at most 40 characters.' } },
  },
  isDeferred: false, // Otherwise Claude may agree to the new name without saving it.
}

export async function chosenName($: EngineInterface): Promise<string | undefined> {
  try {
    const name = await $.store.get(KEY)
    return typeof name === 'string' && USABLE.test(name) ? name : undefined
  } catch {
    return undefined // Claude must still answer.
  }
}

/** Saves a name, or forgets it if empty. Returns what to tell you, and Claude; nothing for Claude if the name cannot be used. */
export async function chooseName($: EngineInterface, wish: string): Promise<{ text: string; forClaude?: string }> {
  const name = wish.trim().replace(/\s+/g, ' ')
  if (name === '') {
    await $.store.delete(KEY)
    return { text: 'Claude has no chosen name for you any more.', forClaude: 'The person no longer wants the name they chose with Jarvis. Stop using it.' }
  }
  if (!USABLE.test(name)) return { text: 'That name cannot be used. Take at most 40 letters, digits, spaces, dots, hyphens and apostrophes.' }
  await $.store.set(KEY, name)
  return { text: `Claude calls you ${name} from now on.`, forClaude: aboutName(name) }
}

/** What Claude is told. The voice on a call is another assistant, which add-ons cannot reach, but it hears Claude's replies. */
export function aboutName(name: string): string {
  return `The person chose to be called "${name}". When you address them by name, use this one, not a name from their account, email address or computer. If they choose another during the conversation, the latest counts. On a voice call, the voice that speaks to them is a separate assistant that was not told this and may use the name on their account, but it hears your replies. So begin your first reply on a call with "${name}," and do so again whenever the record of the call shows it used another name.`
}
