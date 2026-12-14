import { useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { importRoster, type ImportResult } from '../../api/employees'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
import { Table } from '../../components/Table'
import { t } from '../../i18n/language'
import { CatalogsNav } from '../catalogs/CatalogsNav'

const HEADER = 'numero_empleado;nombre_completo;correo_trabajo;puesto;unidad;fecha_ingreso;jefe'

/**
 * UI.md section 6: preview, per-row errors, success, and the header it expects on screen. The
 * preview is the import: same rows, same validations, only the writes are skipped, so confirming
 * cannot surprise anybody with a different outcome than the one they just read.
 */
export function RosterImport() {
  const [file, setFile] = useState<File | null>(null)
  const [preview, setPreview] = useState<ImportResult | null>(null)
  const [result, setResult] = useState<ImportResult | null>(null)
  const [failure, setFailure] = useState<ApiFailure | null>(null)
  const [busy, setBusy] = useState(false)

  async function run(confirm: boolean) {
    if (!file) {
      return
    }

    setBusy(true)
    setFailure(null)

    try {
      const imported = await importRoster(currentToken(), file, !confirm)

      if (confirm) {
        setResult(imported)
        setPreview(null)
      } else {
        setPreview(imported)
        setResult(null)
      }
    } catch (error) {
      if (error instanceof ApiFailure) {
        setFailure(error)
        setPreview(null)
        setResult(null)
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <article className="page">
      <header className="page__head">
        <div>
          <h1>{t('Importar personal', 'Import staff')}</h1>
          <p className="meta">
            {t(
              'Un archivo separado por punto y coma. El número de empleado identifica a la persona: si ya existe, la fila la actualiza en lugar de duplicarla.',
              'A semicolon-separated file. The employee number identifies the person: if it already exists, the row updates it instead of duplicating it.',
            )}
          </p>
        </div>
        <Link className="button button--quiet" to="/catalogos/personal">
          <span className="button__label">{t('Volver al personal', 'Back to staff')}</span>
        </Link>
      </header>

      <CatalogsNav />

      <p className="meta">{t('El encabezado que espera: ', 'The header it expects: ')}</p>
      <p className="mono preview">{HEADER}</p>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'CSV_HEADER_INVALID'
              ? t(
                  'El archivo no trae todas las columnas que el encabezado necesita, así que no se importó ninguna fila.',
                  'The file does not have every column the header requires, so no rows were imported.',
                )
              : t('No se pudo leer el archivo.', 'The file could not be read.')
          }
        />
      ) : null}

      <div className="field">
        <label className="field__label" htmlFor="archivo">
          {t('Archivo CSV', 'CSV file')}
        </label>
        <div className="file">
          <input
            id="archivo"
            className="visually-hidden"
            type="file"
            accept=".csv,text/csv"
            onChange={(event) => {
              setFile(event.target.files?.[0] ?? null)
              setPreview(null)
              setResult(null)
            }}
          />
          <label className="button button--quiet" htmlFor="archivo">
            <span className="button__label">{t('Elegir archivo', 'Choose file')}</span>
          </label>
          <span className="meta">{file ? file.name : t('Ningún archivo elegido', 'No file chosen')}</span>
        </div>
      </div>

      <div className="form__actions">
        <Button loading={busy} disabled={!file} onClick={() => void run(false)}>
          {t('Ver la vista previa', 'See the preview')}
        </Button>
        {preview && preview.created + preview.updated > 0 ? (
          <Button variant="quiet" loading={busy} onClick={() => void run(true)}>
            {t(
              `Confirmar e importar ${preview.created + preview.updated} ${
                preview.created + preview.updated === 1 ? 'fila' : 'filas'
              }`,
              `Confirm and import ${preview.created + preview.updated} ${
                preview.created + preview.updated === 1 ? 'row' : 'rows'
              }`,
            )}
          </Button>
        ) : null}
      </div>

      {preview ? (
        <section className="form__section" aria-labelledby="vista-previa">
          <h2 id="vista-previa">{t('Vista previa', 'Preview')}</h2>
          <p className="meta">
            {t(
              `Se crearían ${preview.created}, se actualizarían ${preview.updated} y se rechazarían ${preview.rejected}. Nada se ha guardado todavía.`,
              `${preview.created} would be created, ${preview.updated} updated and ${preview.rejected} rejected. Nothing has been saved yet.`,
            )}
          </p>
          <ResultTable result={preview} />
        </section>
      ) : null}

      {result ? (
        <section className="form__section" aria-labelledby="importado">
          <h2 id="importado">{t('Importado', 'Imported')}</h2>
          <p className="note">
            {t(
              `${result.created} creadas, ${result.updated} actualizadas y ${result.rejected} rechazadas.`,
              `${result.created} created, ${result.updated} updated and ${result.rejected} rejected.`,
            )}
          </p>
          <ResultTable result={result} />
        </section>
      ) : null}
    </article>
  )
}

function ResultTable({ result }: { result: ImportResult }) {
  return (
    <Table>
      <caption className="visually-hidden">{t('Resultado por fila', 'Result by row')}</caption>
      <thead>
        <tr>
          <th scope="col" className="table__number">{t('Línea', 'Line')}</th>
          <th scope="col">{t('Número', 'Number')}</th>
          <th scope="col">{t('Resultado', 'Result')}</th>
          <th scope="col">{t('Motivo', 'Reason')}</th>
        </tr>
      </thead>
      <tbody>
        {result.rows.map((row) => (
          <tr key={`${row.line}-${row.employeeNumber}`}>
            <td className="table__number mono">{row.line}</td>
            <td className="mono">{row.employeeNumber}</td>
            <td>
              {row.status === 'created'
                ? t('Se crea', 'Created')
                : row.status === 'updated'
                  ? t('Se actualiza', 'Updated')
                  : t('Rechazada', 'Rejected')}
            </td>
            <td className="meta">
              {row.status === 'rejected' ? `${reason(row)} ` : null}
              {row.code ? <span className="mono">{row.code}</span> : null}
            </td>
          </tr>
        ))}
      </tbody>
    </Table>
  )
}

/**
 * The API answers with a code and the offending value, never with a sentence to read aloud: the
 * interface speaks Spanish, so the sentence is built here from data.
 */
function reason(row: { code: string | null; detail: string | null }): string {
  switch (row.code) {
    case 'NOT_FOUND':
      return t(
        `No existe «${row.detail ?? 'el dato indicado'}» en el catálogo.`,
        `«${row.detail ?? 'the given value'}» does not exist in the catalog.`,
      )
    case 'POSITION_OCCUPIED':
      return t(
        `El puesto «${row.detail ?? ''}» ya tiene ocupante.`,
        `The position «${row.detail ?? ''}» already has a holder.`,
      )
    case 'VALIDATION_FAILED':
      return row.detail
        ? t(`Revisa «${row.detail}»: no es válido.`, `Check «${row.detail}»: it is not valid.`)
        : t('La fila no es válida.', 'The row is not valid.')
    default:
      return t('La fila fue rechazada.', 'The row was rejected.')
  }
}
