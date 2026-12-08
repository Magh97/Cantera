export type MarkVariant = 'a' | 'b' | 'c'

// The top band is the only difference between the three directions: a continuous ramp (A),
// a quarry step with a ledge (B), and the mirrored step that rises to the right (C).
const TOP: Record<MarkVariant, string> = {
  a: 'M10 9 H40 L54 21 H10 Z',
  b: 'M10 9 H36 L44 15 H54 V21 H10 Z',
  c: 'M10 15 H20 L28 9 H54 V21 H10 Z',
}

export function Mark({
  variant = 'c',
  size = 64,
  color = '#1B1D19',
  title = 'Cantera',
}: {
  variant?: MarkVariant
  size?: number
  color?: string
  /** The accessible name. Pass null where the mark sits inside an already labelled link. */
  title?: string | null
}) {
  const a11y =
    title === null
      ? { 'aria-hidden': true as const }
      : { role: 'img' as const, 'aria-label': title }

  return (
    <svg viewBox="0 0 64 64" width={size} height={size} fill={color} {...a11y}>
      <path d={TOP[variant]} />
      <rect x="10" y="26" width="44" height="12" />
      <rect x="10" y="43" width="44" height="12" />
    </svg>
  )
}
