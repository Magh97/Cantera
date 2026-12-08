import { Mark, type MarkVariant } from './Mark'
import './brand.css'

const variants: { id: MarkVariant; name: string; note: string; chosen?: boolean }[] = [
  {
    id: 'a',
    name: 'A · Rampa',
    note: 'Corte diagonal continuo en la banda superior. La más limpia y la que mejor escala a 16 px.',
  },
  {
    id: 'b',
    name: 'B · Escalón',
    note: 'Escalón de cantera con repisa. La más fiel al símbolo actual y la más reconocible como “bloque cortado”.',
  },
  {
    id: 'c',
    name: 'C · Escalón espejado',
    note: 'El escalón sube hacia la derecha. Es la dirección elegida: dinámica, sugiere crecimiento sin perder los estratos.',
    chosen: true,
  },
]

const palette: { name: string; hex: string }[] = [
  { name: 'Papel', hex: '#F5F4F0' },
  { name: 'Piedra', hex: '#EFEEEA' },
  { name: 'Gris cálido', hex: '#D9D9D2' },
  { name: 'Tinta', hex: '#1B1D19' },
  { name: 'Oliva', hex: '#5C5E3F' },
  { name: 'Oliva claro', hex: '#E2E2D3' },
]

/**
 * A dev-only comparison page at /brand. It renders the three SVG directions at real sizes, on
 * paper, ink and olive, plus the lockup and the palette, so a direction can be chosen by eye
 * rather than from a description.
 */
export function BrandPreview() {
  return (
    <div className="brand-preview">
      <header className="brand__header">
        <p className="brand__eyebrow">CANTERA · IDENTIDAD</p>
        <h1>Propuestas de símbolo</h1>
        <p className="brand__lead">
          Tres direcciones construidas en SVG, a tamaño real. La C es la elegida para integrar:
          dinámica y reconocible como un bloque de cantera con sus estratos.
        </p>
      </header>

      {variants.map((variant) => (
        <section className="brand__variant" key={variant.id}>
          <div className="brand__info">
            <h2>
              {variant.name}
              {variant.chosen ? <span className="brand__badge">Elegida</span> : null}
            </h2>
            <p>{variant.note}</p>
          </div>

          <div className="brand__row">
            <figure className="brand__tile">
              <Mark variant={variant.id} size={96} title={`Propuesta ${variant.id.toUpperCase()}`} />
              <figcaption>96 px</figcaption>
            </figure>
            <figure className="brand__tile">
              <Mark variant={variant.id} size={64} title={`Propuesta ${variant.id.toUpperCase()}`} />
              <figcaption>64 px</figcaption>
            </figure>
            <figure className="brand__tile">
              <Mark variant={variant.id} size={32} title={`Propuesta ${variant.id.toUpperCase()}`} />
              <figcaption>32 px</figcaption>
            </figure>
            <figure className="brand__tile">
              <Mark variant={variant.id} size={16} title={`Propuesta ${variant.id.toUpperCase()}`} />
              <figcaption>16 px</figcaption>
            </figure>
            <figure className="brand__tile brand__tile--ink">
              <Mark variant={variant.id} size={64} color="#FFFFFF" title={`Propuesta ${variant.id.toUpperCase()} invertida`} />
              <figcaption>Invertida</figcaption>
            </figure>
            <figure className="brand__tile brand__tile--olive">
              <Mark variant={variant.id} size={64} color="#FFFFFF" title={`Propuesta ${variant.id.toUpperCase()} sobre oliva`} />
              <figcaption>Sobre oliva</figcaption>
            </figure>
          </div>

          <div className="brand__lockup">
            <Mark variant={variant.id} size={56} />
            <span className="brand__wordmark">cantera</span>
          </div>
        </section>
      ))}

      <section className="brand__palette">
        <h2>Paleta</h2>
        <div className="brand__swatches">
          {palette.map((swatch) => (
            <div className="brand__swatch" key={swatch.hex}>
              <span className="brand__chip" style={{ background: swatch.hex }} />
              <span className="brand__swatch-name">{swatch.name}</span>
              <span className="brand__swatch-hex">{swatch.hex}</span>
            </div>
          ))}
        </div>
      </section>

      <footer className="brand__foot">
        SVG en <code>landing/public/brand/</code> · wordmark en IBM Plex Serif Medium
      </footer>
    </div>
  )
}
