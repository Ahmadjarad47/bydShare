import { InjectionToken, inject } from '@angular/core';
import { DOCUMENT } from '@angular/common';

/** Browsers enable WebCodecs only in secure contexts; plain http://<lan-ip> is not one, https://<lan-ip> (self-signed) is. */

export const SECURE_PORT = 27185;

export interface LocationLike {
  protocol: string;
  hostname: string;
}

/** Whether to suggest the https address: the page is on plain http and the browser says it is not secure. */
export function needsSecureTip(isSecureContext: boolean | undefined, location: LocationLike): boolean {
  return isSecureContext === false && location.protocol === 'http:' && location.hostname !== '';
}

/** The https address of the same phone, e.g. https://192.168.43.1:27185 (IPv6 hosts are bracketed). */
export function secureUrl(location: LocationLike): string {
  const host = location.hostname.includes(':') && !location.hostname.startsWith('[') ? `[${location.hostname}]` : location.hostname;
  return `https://${host}:${SECURE_PORT}`;
}

export interface PageContext {
  location: LocationLike;
  isSecureContext: boolean | undefined;
}

/** The current page's address and security state (replaceable in tests). */
export const PAGE_CONTEXT = new InjectionToken<PageContext>('PAGE_CONTEXT', {
  providedIn: 'root',
  factory: () => {
    const doc = inject(DOCUMENT);
    return { location: doc.location, isSecureContext: doc.defaultView?.isSecureContext };
  },
});
