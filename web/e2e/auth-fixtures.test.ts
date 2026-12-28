import assert from 'node:assert/strict';
import { createHash, randomBytes } from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import test from 'node:test';
import { reserveFreshTotpCode } from './auth-fixtures.ts';

const BASE32_ALPHABET = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';

function generateTestTotpSecret(): string {
  const bytes = randomBytes(20);
  let bits = 0;
  let value = 0;
  let output = '';
  for (const byte of bytes) {
    value = (value << 8) | byte;
    bits += 8;
    while (bits >= 5) {
      output += BASE32_ALPHABET[(value >>> (bits - 5)) & 31];
      bits -= 5;
    }
  }
  if (bits > 0) {
    output += BASE32_ALPHABET[(value << (5 - bits)) & 31];
  }
  return output;
}

test('reserveFreshTotpCode returns valid 6-digit codes and never reuses the same step concurrently', async () => {
  const secret = generateTestTotpSecret();
  const scopeKey = `unit-concurrent-${Date.now()}-${Math.random()}`;
  const [c1, c2] = await Promise.all([
    reserveFreshTotpCode(secret, scopeKey),
    reserveFreshTotpCode(secret, scopeKey),
  ]);

  assert.match(c1, /^\d{6}$/);
  assert.match(c2, /^\d{6}$/);
  assert.notEqual(c1, c2);

  // Verify lock file is cleaned up and state file contains numeric counter only
  const runId =
    process.env.E2E_TOTP_RUN_ID ??
    process.env.GITHUB_RUN_ID ??
    String(process.ppid);
  const stepId = createHash('sha256')
    .update(`${runId}:${scopeKey}:${secret}`)
    .digest('hex')
    .slice(0, 20);
  const stateFile = path.join(os.tmpdir(), `rf-e2e-totp-${stepId}.txt`);
  const lockFile = `${stateFile}.lock`;
  assert.equal(fs.existsSync(lockFile), false);
  const stateValue = fs.readFileSync(stateFile, 'utf8').trim();
  assert.match(stateValue, /^\d+$/);
  fs.rmSync(stateFile, { force: true });
});

test('reserveFreshTotpCode recovers from a stale lock file (>120s old)', async () => {
  const secret = generateTestTotpSecret();
  const scopeKey = `unit-stale-${Date.now()}-${Math.random()}`;
  const runId =
    process.env.E2E_TOTP_RUN_ID ??
    process.env.GITHUB_RUN_ID ??
    String(process.ppid);
  const stepId = createHash('sha256')
    .update(`${runId}:${scopeKey}:${secret}`)
    .digest('hex')
    .slice(0, 20);
  const stateFile = path.join(os.tmpdir(), `rf-e2e-totp-${stepId}.txt`);
  const lockFile = `${stateFile}.lock`;

  fs.writeFileSync(lockFile, 'stale', { encoding: 'utf8', mode: 0o600 });
  const staleTime = new Date(Date.now() - 180_000);
  fs.utimesSync(lockFile, staleTime, staleTime);

  const code = await reserveFreshTotpCode(secret, scopeKey);
  assert.match(code, /^\d{6}$/);
  assert.equal(fs.existsSync(lockFile), false);
  const stateValue = fs.readFileSync(stateFile, 'utf8').trim();
  assert.match(stateValue, /^\d+$/);
  fs.rmSync(stateFile, { force: true });
});
