import { environment } from '../../../environments/environment';

export function apiUrl(path: string): string {
  return `${environment.apiBase}/api/${environment.apiVersion}/${path}`;
}

export function readCookie(name: string): string | null {
  const match = document.cookie.match(new RegExp('(?:^|; )' + name.replace(/([.$?*|{}()[\]\\/+^])/g, '\\$1') + '=([^;]*)'));
  return match ? decodeURIComponent(match[1]) : null;
}
