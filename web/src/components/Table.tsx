import { useId, useLayoutEffect, useRef, type ReactNode } from 'react'
import { t } from '../i18n/language'

/**
 * A `.table` that becomes a list of cards under 760 px. The labels come from the header row, so a
 * screen keeps one table and the narrow layout does not duplicate every column by hand. The cells
 * carry the header text in `data-label`; the CSS prints it before the value.
 */
export function Table({ children, className }: { children: ReactNode; className?: string }) {
  const ref = useRef<HTMLTableElement>(null)

  useLayoutEffect(() => {
    const table = ref.current

    if (!table) {
      return
    }

    const headers = Array.from(table.querySelectorAll('thead th')).map(
      (cell) => cell.textContent?.trim() ?? '',
    )

    table.querySelectorAll('tbody tr').forEach((row) => {
      Array.from(row.children).forEach((cell, index) => {
        if (cell instanceof HTMLElement && headers[index]) {
          cell.dataset.label = headers[index]
        }
      })
    })
  })

  return (
    <table ref={ref} className={`table table--cards${className ? ` ${className}` : ''}`}>
      {children}
    </table>
  )
}

/**
 * The matrix a list of cards would falsify: comparison columns that only mean something side by
 * side. The grid stays a grid and scrolls inside its own viewport instead of pushing the page
 * sideways. The viewport is focusable so arrow keys reach it, and under 760 px a printed line says
 * the table moves — a scrollbar alone is invisible on a phone.
 */
export function ScrollTable({
  children,
  className,
  label,
}: {
  children: ReactNode
  className?: string
  label: string
}) {
  const hintId = useId()

  return (
    <div className="table-scroll">
      <p className="meta table-scroll__hint" id={hintId}>
        {t(
          'La tabla es más ancha que la hoja: desliza de lado para ver todas las columnas.',
          'The table is wider than the sheet: swipe sideways to see every column.',
        )}
      </p>
      <div
        className="table-scroll__viewport"
        role="region"
        aria-label={label}
        aria-describedby={hintId}
        tabIndex={0}
      >
        <table className={`table${className ? ` ${className}` : ''}`}>{children}</table>
      </div>
    </div>
  )
}
