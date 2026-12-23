import { asset } from '../asset'
import { Icon } from '../components/Icon'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'
import './product-shots.css'

/**
 * Real captures of the app, not illustrations. The hero shot is the pipeline board; the pair
 * below is the candidate record and the timing dashboard. Alt text is built from the caption so
 * a screen reader gets the same explanation a sighted visitor reads.
 */
export function ProductShots() {
  const { t } = useLanguage()

  const alt = (title: CopyKey, body: CopyKey) => `${t(title)} â€” ${t(body)}`

  return (
    <section className="product-shots" id="producto">
      <div className="wrapper">
        <div className="section-header-row">
          <div className="section-header-text">
            <p className="product-shots__kicker">{t('product.kicker')}</p>
            <h2 className="sec-title">{t('product.title')}</h2>
            <p className="sec-desc">{t('product.desc')}</p>
          </div>
          <a href="#demo" className="text-link-arrow">
            {t('cta.demo')}
            <Icon name="arrow" size={14} />
          </a>
        </div>

        <figure className="product-shot product-shot--hero">
          <img
            src={asset('/product/embudo.png')}
            alt={alt('product.c1t', 'product.c1d')}
            width={1440}
            height={900}
            loading="lazy"
          />
          <figcaption>
            <h3>{t('product.c1t')}</h3>
            <p>{t('product.c1d')}</p>
          </figcaption>
        </figure>

        <div className="product-shots__grid">
          <figure className="product-shot">
            <img
              src={asset('/product/candidato.png')}
              alt={alt('product.c2t', 'product.c2d')}
              width={1440}
              height={900}
              loading="lazy"
            />
            <figcaption>
              <h3>{t('product.c2t')}</h3>
              <p>{t('product.c2d')}</p>
            </figcaption>
          </figure>

          <figure className="product-shot">
            <img
              src={asset('/product/tiempos.png')}
              alt={alt('product.c3t', 'product.c3d')}
              width={1440}
              height={900}
              loading="lazy"
            />
            <figcaption>
              <h3>{t('product.c3t')}</h3>
              <p>{t('product.c3d')}</p>
            </figcaption>
          </figure>

          <figure className="product-shot">
            <img
              src={asset('/product/aprobacion.png')}
              alt={alt('product.c4t', 'product.c4d')}
              width={1440}
              height={900}
              loading="lazy"
            />
            <figcaption>
              <h3>{t('product.c4t')}</h3>
              <p>{t('product.c4d')}</p>
            </figcaption>
          </figure>

          <figure className="product-shot">
            <img
              src={asset('/product/colocaciones.png')}
              alt={alt('product.c5t', 'product.c5d')}
              width={1440}
              height={900}
              loading="lazy"
            />
            <figcaption>
              <h3>{t('product.c5t')}</h3>
              <p>{t('product.c5d')}</p>
            </figcaption>
          </figure>
        </div>

        <p className="product-shots__note">{t('product.note')}</p>
      </div>
    </section>
  )
}
