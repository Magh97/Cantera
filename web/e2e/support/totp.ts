import { createHmac } from 'node:crypto'

const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'

/** RFC 6238 from the browser side of the suite: the code an authenticator would show now. */
export function totp(secret: string, at: number = Date.now()): string {
  const step = Math.floor(at / 1000 / 30)
  const counter = Buffer.alloc(8)
  counter.writeBigInt64BE(BigInt(step))

  const hash = createHmac('sha1', decode(secret)).update(counter).digest()
  const offset = hash[hash.length - 1] & 0x0f
  const binary =
    ((hash[offset] & 0x7f) << 24) |
    (hash[offset + 1] << 16) |
    (hash[offset + 2] << 8) |
    hash[offset + 3]

  return String(binary % 1_000_000).padStart(6, '0')
}

function decode(secret: string): Buffer {
  const cleaned = secret.trim().replace(/=+$/, '').toUpperCase()
  const bytes: number[] = []

  let buffer = 0
  let bits = 0

  for (const character of cleaned) {
    const index = alphabet.indexOf(character)

    if (index < 0) {
      throw new Error('The secret is not base32.')
    }

    buffer = (buffer << 5) | index
    bits += 5

    if (bits >= 8) {
      bytes.push((buffer >> (bits - 8)) & 0xff)
      bits -= 8
    }
  }

  return Buffer.from(bytes)
}
