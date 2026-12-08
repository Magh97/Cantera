import { useRef, useState, type FormEvent } from 'react'
import { useLanguage } from '../i18n/LanguageContext'

interface Fields {
  name: string
  company: string
  email: string
  size: string
  message: string
  consent: boolean
}

type Errors = Partial<Record<keyof Fields, string>>
type Status = 'idle' | 'sending' | 'success' | 'error'

const EMPTY: Fields = {
  name: '',
  company: '',
  email: '',
  size: '',
  message: '',
  consent: false,
}

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/

/**
 * The demo request. Validation is inline and each error is linked to its field with
 * aria-describedby and aria-invalid, and the focus moves to the first invalid field.
 *
 * The submission reads VITE_DEMO_ENDPOINT. When it is absent the form simulates success and
 * says so: there is no CMS and no CRM wired yet, and pretending otherwise would be a lie.
 */
export function DemoForm() {
  const { t } = useLanguage()
  const formRef = useRef<HTMLFormElement>(null)
  const [fields, setFields] = useState<Fields>(EMPTY)
  const [errors, setErrors] = useState<Errors>({})
  const [status, setStatus] = useState<Status>('idle')
  const [simulated, setSimulated] = useState(false)

  const set = <K extends keyof Fields>(key: K, value: Fields[K]) =>
    setFields((prev) => ({ ...prev, [key]: value }))

  function validate(): Errors {
    const next: Errors = {}

    if (!fields.name.trim()) {
      next.name = t('demo.required')
    }
    if (!fields.company.trim()) {
      next.company = t('demo.required')
    }
    if (!EMAIL.test(fields.email.trim())) {
      next.email = t('demo.invalidEmail')
    }
    if (!fields.size) {
      next.size = t('demo.required')
    }
    if (!fields.consent) {
      next.consent = t('demo.mustConsent')
    }

    return next
  }

  function focusFirstInvalid() {
    const invalid = formRef.current?.querySelector<HTMLElement>('[aria-invalid="true"]')
    invalid?.focus()
  }

  async function submitDemo(payload: Omit<Fields, 'consent'>) {
    const endpoint = import.meta.env.VITE_DEMO_ENDPOINT as string | undefined

    if (!endpoint) {
      await new Promise((resolve) => window.setTimeout(resolve, 600))
      setSimulated(true)
      return
    }

    setSimulated(false)

    const response = await fetch(endpoint, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(payload),
    })

    if (!response.ok) {
      throw new Error(`The demo endpoint answered ${response.status}.`)
    }
  }

  async function onSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    const next = validate()
    setErrors(next)

    if (Object.keys(next).length > 0) {
      focusFirstInvalid()
      return
    }

    setStatus('sending')

    try {
      await submitDemo({
        name: fields.name.trim(),
        company: fields.company.trim(),
        email: fields.email.trim(),
        size: fields.size,
        message: fields.message.trim(),
      })
      setStatus('success')
      setFields(EMPTY)
    } catch {
      setStatus('error')
    }
  }

  const field = (key: keyof Fields) => ({
    'aria-invalid': errors[key] ? true : undefined,
    'aria-describedby': errors[key] ? `${key}-error` : undefined,
  })

  return (
    <form ref={formRef} className="demo-form" onSubmit={onSubmit} noValidate>
      <div className="form-grid">
        <div className="form-group">
          <label className="form-label" htmlFor="f-name">
            {t('demo.fName')} <span className="req" aria-hidden="true">*</span>
          </label>
          <input
            id="f-name"
            className="form-input"
            type="text"
            autoComplete="name"
            value={fields.name}
            onChange={(event) => set('name', event.target.value)}
            {...field('name')}
          />
          {errors.name ? <p className="field-error" id="name-error" role="alert">{errors.name}</p> : null}
        </div>

        <div className="form-group">
          <label className="form-label" htmlFor="f-company">
            {t('demo.fCompany')} <span className="req" aria-hidden="true">*</span>
          </label>
          <input
            id="f-company"
            className="form-input"
            type="text"
            autoComplete="organization"
            value={fields.company}
            onChange={(event) => set('company', event.target.value)}
            {...field('company')}
          />
          {errors.company ? <p className="field-error" id="company-error" role="alert">{errors.company}</p> : null}
        </div>

        <div className="form-group">
          <label className="form-label" htmlFor="f-email">
            {t('demo.fEmail')} <span className="req" aria-hidden="true">*</span>
          </label>
          <input
            id="f-email"
            className="form-input"
            type="email"
            autoComplete="email"
            value={fields.email}
            onChange={(event) => set('email', event.target.value)}
            {...field('email')}
          />
          {errors.email ? <p className="field-error" id="email-error" role="alert">{errors.email}</p> : null}
        </div>

        <div className="form-group">
          <label className="form-label" htmlFor="f-size">
            {t('demo.fSize')} <span className="req" aria-hidden="true">*</span>
          </label>
          <select
            id="f-size"
            className="form-select"
            value={fields.size}
            onChange={(event) => set('size', event.target.value)}
            {...field('size')}
          >
            <option value="">{t('demo.fSelect')}</option>
            <option value="1-20">1 – 20</option>
            <option value="21-100">21 – 100</option>
            <option value="101-500">101 – 500</option>
            <option value="500+">500+</option>
          </select>
          {errors.size ? <p className="field-error" id="size-error" role="alert">{errors.size}</p> : null}
        </div>

        <div className="form-group form-group--full">
          <label className="form-label" htmlFor="f-message">{t('demo.fMessage')}</label>
          <textarea
            id="f-message"
            className="form-textarea"
            value={fields.message}
            onChange={(event) => set('message', event.target.value)}
          />
        </div>
      </div>

      <div className="consent">
        <input
          id="f-consent"
          type="checkbox"
          checked={fields.consent}
          onChange={(event) => set('consent', event.target.checked)}
          aria-invalid={errors.consent ? true : undefined}
          aria-describedby={errors.consent ? 'consent-error' : undefined}
        />
        <label htmlFor="f-consent">
          {t('demo.fConsentPrefix')}{' '}
          <a href="#privacidad">{t('demo.fConsentLink')}</a> {t('demo.fConsentSuffix')}
        </label>
      </div>
      {errors.consent ? <p className="field-error" id="consent-error" role="alert">{errors.consent}</p> : null}

      <button type="submit" className="btn btn-olive form-submit" disabled={status === 'sending'}>
        {status === 'sending' ? t('demo.sending') : t('demo.submit')}
      </button>

      <div className="form-status-region" role="status" aria-live="polite">
        {status === 'success' ? (
          <>
            <p className="form-success">{t('demo.success')}</p>
            {simulated ? <p className="form-simulated">{t('demo.simulated')}</p> : null}
          </>
        ) : null}
        {status === 'error' ? <p className="form-error-status">{t('demo.error')}</p> : null}
      </div>
    </form>
  )
}
