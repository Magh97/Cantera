import { asset } from '../asset'
import { Mark } from './Mark'
import './brand.css'

const palette: { name: string; hex: string }[] = [
  { name: 'Papel', hex: '#F5F4F0' },
  { name: 'Piedra', hex: '#EFEEEA' },
  { name: 'Gris cÃ¡lido', hex: '#D9D9D2' },
  { name: 'Tinta', hex: '#1B1D19' },
  { name: 'Oliva', hex: '#5C5E3F' },
  { name: 'Oliva claro', hex: '#E2E2D3' },
]

/**
 * The brand page at /brand. It shows the chosen mark (direction C) at real sizes, on paper, ink
 * and olive, with the lockup, the app icon, the favicons and the palette.
 */
export function BrandPreview() {
  return (
    <div className="brand-preview">
      <header className="brand__header">
        <p className="brand__eyebrow">CANTERA Â· IDENTIDAD</p>
        <h1>Marca Cantera</h1>
        <p className="brand__lead">
          DirecciÃ³n C: escalÃ³n espejado. Tres estratos con la banda superior subiendo hacia la
          derecha; el corte de la cantera en un bloque sÃ³lido.
        </p>
      </header>

      <section className="brand__hero">
        <div className="brand__hero-mark">
          <Mark size={160} title="Cantera" />
        </div>
        <div className="brand__hero-lockup">
          <Mark size={56} title={null} />
          <span className="brand__wordmark">cantera</span>
        </div>
      </section>

      <section className="brand__variant">
        <h2>TamaÃ±os y fondos</h2>
        <div className="brand__row">
          <figure className="brand__tile">
            <Mark size={96} title="Cantera 96 px" />
            <figcaption>96 px</figcaption>
          </figure>
          <figure className="brand__tile">
            <Mark size={64} title="Cantera 64 px" />
            <figcaption>64 px</figcaption>
          </figure>
          <figure className="brand__tile">
            <Mark size={32} title="Cantera 32 px" />
            <figcaption>32 px</figcaption>
          </figure>
          <figure className="brand__tile">
            <Mark size={16} title="Cantera 16 px" />
            <figcaption>16 px</figcaption>
          </figure>
          <figure className="brand__tile brand__tile--ink">
            <Mark size={64} color="#FFFFFF" title="Cantera invertida" />
            <figcaption>Invertida</figcaption>
          </figure>
          <figure className="brand__tile brand__tile--olive">
            <Mark size={64} color="#FFFFFF" title="Cantera sobre oliva" />
            <figcaption>Sobre oliva</figcaption>
          </figure>
        </div>
      </section>

      <section className="brand__variant">
        <h2>Aplicaciones</h2>
        <div className="brand__row">
          <figure className="brand__tile brand__tile--wide">
            <img src={asset('/brand/app-icon-c.svg')} alt="App icon de Cantera" width={128} height={128} />
            <figcaption>App icon</figcaption>
          </figure>
          <figure className="brand__tile brand__tile--wide">
            <img
              src={asset('/brand/export/app-icon-c-1024.png')}
              alt="App icon de Cantera a 1024 px"
              width={128}
              height={128}
            />
            <figcaption>PNG 1024</figcaption>
          </figure>
          <figure className="brand__tile brand__tile--wide">
            <img src={asset('/favicon-32.png')} alt="Favicon de Cantera a 32 px" width={32} height={32} />
            <figcaption>Favicon 32</figcaption>
          </figure>
          <figure className="brand__tile brand__tile--wide">
            <img src={asset('/favicon-16.png')} alt="Favicon de Cantera a 16 px" width={16} height={16} />
            <figcaption>Favicon 16</figcaption>
          </figure>
        </div>
      </section>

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
        SVG en <code>landing/public/brand/</code> Â· OG en <code>landing/public/og.png</code> Â·
        wordmark en IBM Plex Serif Medium
      </footer>
    </div>
  )
}
