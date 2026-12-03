import { useState } from 'react'
import { Link } from 'react-router'
import { ApiFailure } from '../../api/client'
import { importRoster, type ImportResult } from '../../api/employees'
import { currentToken } from '../../api/session'
import { Button } from '../../components/Button'
import { ErrorNotice } from '../../components/ErrorNotice'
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
          <h1>Importar personal</h1>
          <p className="meta">
            Un archivo separado por punto y coma. El número de empleado identifica a la persona: si ya
            existe, la fila la actualiza en lugar de duplicarla.
          </p>
        </div>
        <Link className="button button--quiet" to="/catalogos/personal">
          <span className="button__label">Volver al personal</span>
        </Link>
      </header>

      <CatalogsNav />

      <p className="meta">El encabezado que espera: </p>
      <p className="mono preview">{HEADER}</p>

      {failure ? (
        <ErrorNotice
          failure={failure}
          message={
            failure.code === 'CSV_HEADER_INVALID'
              ? 'El archivo no trae todas las columnas que el encabezado necesita, así que no se importó ninguna fila.'
              : 'No se pudo leer el archivo.'
          }
        />
      ) : null}

      <div className="field">
        <label className="field__label" htmlFor="archivo">
          Archivo CSV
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
            <span className="button__label">Elegir archivo</span>
          </label>
          <span className="meta">{file ? file.name : 'Ningún archivo elegido'}</span>
        </div>
      </div>

      <div className="form__actions">
        <Button loading={busy} disabled={!file} onClick={() => void run(false)}>
          Ver la vista previa
        </Button>
        {preview && preview.created + preview.updated > 0 ? (
          <Button variant="quiet" loading={busy} onClick={() => void run(true)}>
            Confirmar e importar {preview.created + preview.updated} {preview.created + preview.updated === 1 ? 'fila' : 'filas'}
          </Button>
        ) : null}
      </div>

      {preview ? (
        <section className="form__section" aria-labelledby="vista-previa">
          <h2 id="vista-previa">Vista previa</h2>
          <p className="meta">
            Se crearían {preview.created}, se actualizarían {preview.updated} y se rechazarían{' '}
            {preview.rejected}. Nada se ha guardado todavía.
          </p>
          <ResultTable result={preview} />
        </section>
      ) : null}

      {result ? (
        <section className="form__section" aria-labelledby="importado">
          <h2 id="importado">Importado</h2>
          <p className="note">
            {result.created} creadas, {result.updated} actualizadas y {result.rejected} rechazadas.
          </p>
          <ResultTable result={result} />
        </section>
      ) : null}
    </article>
  )
}

function ResultTable({ result }: { result: ImportResult }) {
  return (
    <table className="table">
      <caption className="visually-hidden">Resultado por fila</caption>
      <thead>
        <tr>
          <th scope="col" className="table__number">Línea</th>
          <th scope="col">Número</th>
          <th scope="col">Resultado</th>
          <th scope="col">Motivo</th>
        </tr>
      </thead>
      <tbody>
        {result.rows.map((row) => (
          <tr key={`${row.line}-${row.employeeNumber}`}>
            <td className="table__number mono">{row.line}</td>
            <td className="mono">{row.employeeNumber}</td>
            <td>
              {row.status === 'created' ? 'Se crea' : row.status === 'updated' ? 'Se actualiza' : 'Rechazada'}
            </td>
            <td className="meta">
              {row.status === 'rejected' ? `${reason(row)} ` : null}
              {row.code ? <span className="mono">{row.code}</span> : null}
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

/**
 * The API answers with a code and the offending value, never with a sentence to read aloud: the
 * interface speaks Spanish, so the sentence is built here from data.
 */
function reason(row: { code: string | null; detail: string | null }): string {
  switch (row.code) {
    case 'NOT_FOUND':
      return `No existe «${row.detail ?? 'el dato indicado'}» en el catálogo.`
    case 'POSITION_OCCUPIED':
      return `El puesto «${row.detail ?? ''}» ya tiene ocupante.`
    case 'VALIDATION_FAILED':
      return row.detail ? `Revisa «${row.detail}»: no es válido.` : 'La fila no es válida.'
    default:
      return 'La fila fue rechazada.'
  }
}
