import { rmSync } from 'node:fs';
import { tokenFile } from './auth';

export default function globalTeardown() {
  rmSync(tokenFile, { force: true });
}
