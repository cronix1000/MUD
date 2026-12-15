import { createHash, randomBytes, scrypt as scryptCallback, timingSafeEqual } from 'node:crypto'
import type { ScryptOptions } from 'node:crypto'
import { promisify } from 'node:util'

const scrypt = promisify(
  (password: string, salt: Buffer, keylen: number, options: ScryptOptions, callback: (err: Error | null, derivedKey: Buffer) => void) =>
    scryptCallback(password, salt, keylen, options, callback),
)

const COST = 16384
const BLOCK_SIZE = 8
const PARALLELISM = 1
const KEY_BYTES = 64
const SALT_BYTES = 16
const MAX_COST = 1 << 20

export const USERNAME_PATTERN = /^[A-Za-z0-9_.-]{3,32}$/
const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/

export async function hashPassword(password: string): Promise<string> {
  const salt = randomBytes(SALT_BYTES)
  const key = await scrypt(password, salt, KEY_BYTES, { N: COST, r: BLOCK_SIZE, p: PARALLELISM })
  return ['scrypt', COST, BLOCK_SIZE, PARALLELISM, salt.toString('hex'), key.toString('hex')].join('$')
}

export async function verifyPassword(password: string, stored: string): Promise<boolean> {
  const [scheme, costText, blockSizeText, parallelismText, saltHex, keyHex] = stored.split('$')
  if (scheme !== 'scrypt') return false
  const cost = Number(costText)
  const blockSize = Number(blockSizeText)
  const parallelism = Number(parallelismText)
  const salt = Buffer.from(saltHex ?? '', 'hex')
  const expected = Buffer.from(keyHex ?? '', 'hex')
  if (![cost, blockSize, parallelism].every((n) => Number.isInteger(n) && n > 0 && n <= MAX_COST)) return false
  if (!salt.length || !expected.length) return false
  try {
    const key = await scrypt(password, salt, expected.length, { N: cost, r: blockSize, p: parallelism })
    return key.length === expected.length && timingSafeEqual(key, expected)
  } catch {
    return false
  }
}

export function isValidUsername(value: unknown): value is string {
  return typeof value === 'string' && USERNAME_PATTERN.test(value)
}

export function isValidPassword(value: unknown): value is string {
  return typeof value === 'string' && value.length >= 8 && value.length <= 200
}

export function isValidEmail(value: unknown): boolean {
  if (value === undefined || value === null || value === '') return true
  return typeof value === 'string' && value.length <= 254 && EMAIL_PATTERN.test(value)
}

export function secretsMatch(provided: string, expected: string): boolean {
  const a = createHash('sha256').update(provided).digest()
  const b = createHash('sha256').update(expected).digest()
  return timingSafeEqual(a, b)
}
