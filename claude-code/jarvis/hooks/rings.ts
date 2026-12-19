/** What Claude is doing, as far as the add-on can tell. It cannot hear who is talking. */
export type Mood = 'ready' | 'thinking' | 'answering' | 'waiting'

/**
 * Behind the rings, so that they are as easy to see in a light terminal. Claude Code rounds the
 * colors of a Raster to steps of 0x11, so most other shades would stand out from the panel.
 */
export const BACK = 0x111111
const COOL = 0x40ceff
const WARM = 0xffb042
const ALERT = 0xff625c
const JOB = 0xffe240

const JOB_GAP = 0.085

// A braille character is a grid of 2 by 4 dots; these are the bits of each row.
const DOTS = [[0x01, 0x08], [0x02, 0x10], [0x04, 0x20], [0x40, 0x80]] as const
const BRAILLE = 0x2800
const UPPER_HALF = 0x2580

export const colorOf = (mood: Mood) => (mood === 'waiting' ? ALERT : mood === 'answering' ? WARM : COOL)

function mix(from: number, to: number, amount: number): number {
  const part = (shift: number) => {
    const [a, b] = [(from >> shift) & 255, (to >> shift) & 255]
    return Math.round(a + (b - a) * Math.min(1, Math.max(0, amount))) << shift
  }
  return part(16) | part(8) | part(0)
}

/** How far an angle is past another, going round: 0 to 360. */
const past = (angle: number, start: number) => (((angle - start) % 360) + 360) % 360

/**
 * Draws the rings of the Jarvis app in a terminal, as the cells of a Raster. Lines are braille
 * dots and the core is half blocks, so both are finer than one character.
 * @param rows Height in rows; the drawing is twice as many columns wide, which looks square.
 * @param time Seconds, for the movement.
 */
export function drawRings(rows: number, mood: Mood, jobs: number, time: number): string {
  const columns = rows * 2
  const radius = rows * 2 // In dots.
  const color = colorOf(mood)
  // More would not fit, or be counted at a glance. While Claude waits for you, nothing else matters.
  const shownJobs = mood === 'waiting' ? 0 : Math.min(jobs, rows < 16 ? 2 : 4)
  const fit = 1 - JOB_GAP * shownJobs // The rest makes room for the job rings.
  const spin = mood === 'waiting' ? 0 : time * 30
  const chase = time * 165

  /** Color and strength of the line at a place, or a strength of 0. */
  function line(distance: number, angle: number): [number, number] {
    for (let i = 0; i < shownJobs; i++) {
      if (Math.abs(distance - (fit + JOB_GAP * (i + 0.6))) * radius > 0.6) continue
      return [JOB, past(angle, i * 90 - 90 + time * (80 - i * 12)) < 70 ? 1 : 0.5]
    }
    const r = distance / fit
    const isOn = (at: number, dots: number) => Math.abs(r - at) * radius * fit <= dots / 2
    if (isOn(0.9, 2.4)) {
      if (mood === 'waiting') return [color, 1] // Closed, and standing still.
      const turned = past(angle, -spin * 0.6)
      const isThick = [[8, 74], [98, 34], [188, 74], [278, 34]].some(([start, sweep]) => past(turned, start!) < sweep!)
      if (isThick) return [color, 0.95]
      return isOn(0.9, 1) ? [color, 0.4] : [color, 0]
    }
    if (mood === 'thinking' && isOn(0.74, 2)) {
      // Two arcs chasing each other, with a fading tail.
      const tail = past(angle, chase) % 180
      if (tail < 100) return [color, (tail / 100) ** 2]
    }
    if (mood === 'answering') {
      const turn = (angle * Math.PI) / 180
      const shape = 0.55 + 0.45 * Math.sin(turn * 5 + time * 4.3) * Math.sin(turn * 8 - time * 3.1)
      if (r >= 0.58 && r <= 0.6 + 0.16 * shape && angle % 7.5 < 3.75) return [color, 0.9]
    } else if (isOn(0.6, 1) && angle % 7.5 < 3.75) return [color, 0.75]
    if (r > 0.33 && r < 0.45 && past(angle, spin * 0.9) % 36 < 27) return [color, 0.8]
    return [color, 0]
  }

  /** The glowing middle, as a color. */
  function core(x: number, y: number): number {
    const r = Math.hypot(x, y) / fit / 0.27
    return r < 0.45 ? mix(0xffffff, color, r) : mix(mix(0xffffff, color, r), BACK, (r - 0.45) / 0.55)
  }

  const words = new Uint32Array(columns * rows * 3)
  for (let row = 0; row < rows; row++)
    for (let column = 0; column < columns; column++) {
      const at = (row * columns + column) * 3
      const [left, top] = [column * 2 - radius, row * 4 - radius]
      if (Math.hypot(left + 1, top + 2) < 0.3 * fit * radius) {
        words.set([UPPER_HALF, core((left + 1) / radius, (top + 1) / radius), core((left + 1) / radius, (top + 3) / radius)], at)
        continue
      }
      let dots = 0
      let [best, strength] = [color, 0]
      for (let y = 0; y < 4; y++)
        for (let x = 0; x < 2; x++) {
          const [dx, dy] = [left + x + 0.5, top + y + 0.5]
          const [hue, power] = line(Math.hypot(dx, dy) / radius, past((Math.atan2(dy, dx) * 180) / Math.PI, 0))
          if (power < 0.06) continue
          dots |= DOTS[y]![x]!
          if (power > strength) [best, strength] = [hue, power]
        }
      words.set([dots === 0 ? 0x20 : BRAILLE + dots, mix(BACK, best, strength), BACK], at)
    }
  return encode(words)
}

/** Standard base64 of the words, lowest byte first, as a Raster takes them. */
function encode(words: Uint32Array): string {
  const bytes = new Uint8Array(words.length * 4)
  const view = new DataView(bytes.buffer)
  words.forEach((word, i) => view.setUint32(i * 4, word, true))
  let text = ''
  for (let i = 0; i < bytes.length; i += 8192) text += String.fromCharCode(...bytes.subarray(i, i + 8192))
  return btoa(text)
}
