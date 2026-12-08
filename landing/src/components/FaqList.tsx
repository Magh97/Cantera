import { useId, useState } from 'react'
import type { CopyKey } from '../i18n/copy'
import { useLanguage } from '../i18n/LanguageContext'
import { Icon } from './Icon'

export interface FaqEntry {
  q: CopyKey
  a: CopyKey
}

/**
 * A disclosure list. The answer stays in the document but is hidden when closed, so a screen
 * reader does not read every collapsed answer, and the trigger carries aria-expanded/controls.
 */
export function FaqList({ items }: { items: FaqEntry[] }) {
  const { t } = useLanguage()
  const base = useId()
  const [open, setOpen] = useState<Record<number, boolean>>({})

  return (
    <div className="faq-list">
      {items.map((item, index) => {
        const isOpen = Boolean(open[index])
        const panelId = `${base}-panel-${index}`
        const triggerId = `${base}-trigger-${index}`

        return (
          <div className={isOpen ? 'faq-item faq-item--open' : 'faq-item'} key={item.q}>
            <h3 className="faq-heading">
              <button
                id={triggerId}
                type="button"
                className="faq-trigger"
                aria-expanded={isOpen}
                aria-controls={panelId}
                onClick={() => setOpen((prev) => ({ ...prev, [index]: !prev[index] }))}
              >
                <span>{t(item.q)}</span>
                <Icon name="plus" size={18} className="faq-plus" />
              </button>
            </h3>
            <div id={panelId} role="region" aria-labelledby={triggerId} className="faq-panel" hidden={!isOpen}>
              <p className="faq-answer">{t(item.a)}</p>
            </div>
          </div>
        )
      })}
    </div>
  )
}
