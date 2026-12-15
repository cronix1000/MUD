#!/usr/bin/env node
import { spawnSync } from 'node:child_process'
import { dirname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

if (!process.env.MUD_DATABASE_URL) {
  console.error('MUD_DATABASE_URL is required (e.g. postgresql://mud_prod:pw@host:5432/mud_prod)')
  process.exit(2)
}

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const runner = resolve(root, 'MudAdmin', 'server', 'utils', 'migrate.cli.ts')

const loader = `
  import { createRequire } from 'node:module'
  const require = createRequire(${JSON.stringify(resolve(root, 'package.json'))})
  const { createJiti } = require('jiti')
  createJiti(process.argv[1])(process.argv[1])
`

const run = spawnSync(
  process.execPath,
  ['--input-type=module', '-e', loader, runner, ...process.argv.slice(2)],
  {
    stdio: 'inherit',
    env: process.env,
  },
)
process.exit(run.status ?? 1)
