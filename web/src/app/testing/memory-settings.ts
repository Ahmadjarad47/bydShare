import { MemoryStorage, SETTINGS_STORAGE } from '../core/settings/settings.service';

/** Provider giving every test an isolated in-memory settings store. */
export const MemorySettings = { provide: SETTINGS_STORAGE, useFactory: () => new MemoryStorage() };
