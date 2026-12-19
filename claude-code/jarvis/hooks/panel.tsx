import type { EngineInterface, RenderInput } from 'claude-code'
import { BACK, colorOf, drawRings, type Mood } from './rings'

/** The rings inside Claude Code, for a PC without the Jarvis app. This is the pane's id. */
export const PANEL = 'jarvis'

const FRAME = 80 // Milliseconds.
const LEAST_ROWS = 6 // Smaller rings cannot be recognized.
const MOST_ROWS = 22
const hex = (color: number) => `#${color.toString(16).padStart(6, '0')}` as const

let mood: Mood = 'ready'
let jobs = 0
let isUp = false
let isStill = false // For people who turned animations off.
let rows = 0 // How tall the rings are in the terminal, or 0 if they do not fit.
let time = 0
let timer: { cancel: () => void } | undefined

/** Whether the panel is open, so that following Claude costs nothing while it is not. */
export const isPanelUp = () => isUp

/** Opens the panel. Returns false if this Claude Code has no place for one. */
export async function openPanel($: EngineInterface): Promise<boolean> {
  try {
    return (await $.ui.open({ id: PANEL, title: 'Jarvis', rows: 13, columns: MOST_ROWS * 2, backgroundColor: hex(BACK) })).isPlaced
  } catch {
    return false // A call must still start.
  }
}

export async function closePanel($: EngineInterface): Promise<void> {
  await $.ui.close({ id: PANEL }).catch(() => undefined) // It may be gone already.
}

/** Opens the panel, or closes it if it is open. Returns whether it is open now. */
export async function togglePanel($: EngineInterface): Promise<boolean> {
  if (!(await $.ui.panes()).some(pane => pane.id === PANEL && pane.isPlaced)) return openPanel($)
  await closePanel($)
  return false
}

export function panelClosed(): void {
  isUp = false
  stop()
}

/** Shows what Claude is doing, and how many things it is working on. */
export function show($: EngineInterface, newMood: Mood, newJobs: number): void {
  if (newMood === mood && newJobs === jobs) return
  ;[mood, jobs] = [newMood, newJobs]
  if (!isUp) return
  $.ui.invalidate('ui.render')
  move($)
}

function words(): string {
  if (mood === 'waiting') return 'Waiting for your answer'
  if (mood === 'ready') return jobs === 0 ? 'Ready' : `Ready, ${jobs} in the background`
  return `${mood === 'thinking' ? 'Thinking' : 'Answering'}${jobs > 1 ? `, ${jobs} things at once` : ''}`
}

/** The rings rest while Claude does, so an idle session costs nothing. */
const isMoving = () => rows > 0 && !isStill && mood !== 'waiting' && (mood !== 'ready' || jobs > 0)

function stop(): void {
  timer?.cancel()
  timer = undefined
}

function move($: EngineInterface): void {
  if (timer !== undefined || !isMoving()) return
  let missed = 0
  timer = $.clock.every(FRAME, async () => {
    if (!isMoving()) return stop()
    time += FRAME / 1000
    const cells = drawRings(rows, mood, jobs, time)
    const { deny } = await $.ui.blit({ requestId: PANEL, key: 'rings', cells }).catch(() => ({ deny: 'failed' }))
    // It takes a moment to be on screen, also after a resize. Behind another panel it is not there at all.
    missed = deny === undefined ? 0 : missed + 1
    if (missed > 25) stop()
  })
}

export async function drawPanel($: EngineInterface, e: RenderInput<'Pane'>) {
  isUp = true
  const { Box, Text } = $.ui.resolve(e)
  const label = <Text bold color={hex(colorOf(mood))}>{words()}</Text>
  // Only a terminal can draw the rings; on a phone or in the desktop app the words remain.
  if (e.surface !== 'terminal') return <Box>{label}</Box>

  isStill = (await $.settings.read({ key: 'prefersReducedMotion' }).catch(() => undefined)) === true
  const room = Math.min(Math.floor(e.props.bodyColumns / 2), e.props.scroll.bodyRows - 1, MOST_ROWS)
  rows = room < LEAST_ROWS ? 0 : room
  if (rows === 0) return <Box>{label}</Box>
  move($)
  const { Raster } = $.ui.resolve(e)
  return (
    <Box flexDirection="column" alignItems="center" width={e.props.bodyColumns} backgroundColor={hex(BACK)}>
      <Raster key="rings" columns={rows * 2} rows={rows} cells={drawRings(rows, mood, jobs, time)} />
      {label}
    </Box>
  )
}
