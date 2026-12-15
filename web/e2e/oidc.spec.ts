import { createSign, generateKeyPairSync, type KeyObject } from 'node:crypto'
import { createServer, type Server } from 'node:http'
import type { AddressInfo } from 'node:net'
import { expect, test, type APIRequestContext, type Page } from '@playwright/test'

/**
 * T-135 and IAM-08 in the browser. A stub issuer serves discovery, authorize, token and JWKS; the
 * tenant is configured through the settings API; the login screen shows the directory button only
 * after that, and the whole redirect flow ends in the shell. The secret is never rendered back.
 */
const email = process.env.CANTERA_E2E_EMAIL ?? 'admin@acme.test'
const password = process.env.CANTERA_E2E_PASSWORD ?? 'Cantera.2026!'

let server: Server
let issuer: string
let privateKey: KeyObject
let publicJwk: Record<string, string>
let nonce = ''

test.beforeAll(async () => {
  const pair = generateKeyPairSync('rsa', { modulusLength: 2048 })
  privateKey = pair.privateKey
  publicJwk = pair.publicKey.export({ format: 'jwk' }) as Record<string, string>

  server = createServer((request, response) => {
    const url = new URL(request.url ?? '/', 'http://stub')

    if (url.pathname === '/.well-known/openid-configuration') {
      response.setHeader('Content-Type', 'application/json')
      response.end(
        JSON.stringify({
          issuer,
          authorization_endpoint: `${issuer}/authorize`,
          token_endpoint: `${issuer}/token`,
          jwks_uri: `${issuer}/jwks`,
        }),
      )
      return
    }

    if (url.pathname === '/authorize') {
      nonce = url.searchParams.get('nonce') ?? ''
      const redirect = url.searchParams.get('redirect_uri') ?? ''
      const state = url.searchParams.get('state') ?? ''
      response.writeHead(302, {
        Location: `${redirect}?code=stub-code&state=${encodeURIComponent(state)}`,
      })
      response.end()
      return
    }

    if (url.pathname === '/jwks') {
      response.setHeader('Content-Type', 'application/json')
      response.end(
        JSON.stringify({
          keys: [{ ...publicJwk, kid: 'stub', alg: 'RS256', use: 'sig' }],
        }),
      )
      return
    }

    if (url.pathname === '/token') {
      let body = ''
      request.on('data', (chunk) => (body += chunk))
      request.on('end', () => {
        const now = Math.floor(Date.now() / 1000)
        const header = Buffer.from(JSON.stringify({ alg: 'RS256', typ: 'JWT', kid: 'stub' })).toString('base64url')
        const payload = Buffer.from(
          JSON.stringify({
            iss: issuer,
            aud: 'cantera-e2e',
            sub: 'stub-admin',
            email,
            email_verified: true,
            nonce,
            iat: now,
            exp: now + 300,
          }),
        ).toString('base64url')

        const signature = createSign('RSA-SHA256')
          .update(`${header}.${payload}`)
          .sign(privateKey)
          .toString('base64url')

        response.setHeader('Content-Type', 'application/json')
        response.end(JSON.stringify({ id_token: `${header}.${payload}.${signature}` }))
      })
      return
    }

    response.writeHead(404)
    response.end()
  })

  await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve))
  issuer = `http://127.0.0.1:${(server.address() as AddressInfo).port}`
})

test.afterAll(async () => {
  await new Promise<void>((resolve) => server.close(() => resolve()))
})

async function token(request: APIRequestContext): Promise<string> {
  const response = await request.post('/api/v1/auth/login', { data: { email, password } })
  expect(response.ok()).toBeTruthy()

  return (await response.json()).accessToken as string
}

async function signIn(page: Page) {
  await page.goto('/')
  await page.getByLabel('Correo corporativo').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
}

test('the directory is configured in settings and signs in through the stub issuer', async ({
  page,
  request,
}) => {
  const authorization = { Authorization: `Bearer ${await token(request)}` }

  try {
    await signIn(page)
    await page.getByRole('link', { name: 'Administración' }).click()
    await page.getByRole('tab', { name: 'Directorio' }).click()

    await page.getByLabel('Emisor').fill(issuer)
    await page.getByLabel('Cliente').fill('cantera-e2e')
    await page.getByLabel('Secreto').fill('stub-secret')
    await page.getByRole('button', { name: 'Guardar los cambios' }).click()
    await expect(page.getByText('Configuración guardada.')).toBeVisible()
    await expect(page.getByLabel('Secreto')).toHaveValue('')

    await page.getByRole('button', { name: 'Salir' }).click()
    await expect(page.getByRole('button', { name: 'Acceso con el directorio' })).toBeVisible()

    await page.getByRole('button', { name: 'Acceso con el directorio' }).click()
    await expect(page.getByRole('navigation', { name: 'Áreas' })).toBeVisible()
    await expect(page.getByText(email)).toBeVisible()
    await expect(page).not.toHaveURL(/oidc_ticket=/)
  } finally {
    // The configuration points at a stub that dies with this spec; clearing it in a finally keeps
    // the other specs' login form unambiguous even when this flow fails.
    const clear = await request.patch('/api/v1/settings', {
      headers: authorization,
      data: { oidcIssuer: null },
    })
    expect(clear.ok()).toBeTruthy()
  }
})
