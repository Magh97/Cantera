// Direction C: three strata with the top band rising to the right. One cut path and two bars.
export function Mark({
  size = 64,
  color = '#1B1D19',
  title = 'Cantera',
}: {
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
      <path d="M10 15 H20 L28 9 H54 V21 H10 Z" />
      <rect x="10" y="26" width="44" height="12" />
      <rect x="10" y="43" width="44" height="12" />
    </svg>
  )
}
