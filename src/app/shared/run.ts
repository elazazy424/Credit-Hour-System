import { WritableSignal } from '@angular/core';
import { Observable } from 'rxjs';
import { NotifyService } from '../core/notify.service';

/** Runs a save/delete request: sets busy while it runs and shows the API's message if it fails. */
export function runRequest<T>(busy: WritableSignal<boolean>, notify: NotifyService, request: Observable<T>, done: (result: T) => void): void {
  busy.set(true);
  request.subscribe({
    next: (result) => {
      busy.set(false);
      done(result);
    },
    error: (e: unknown) => {
      busy.set(false);
      notify.error(e);
    },
  });
}

/** Case-insensitive match of a search text against some fields (for lists the API returns whole). */
export function matches(search: string, ...fields: (string | null | undefined)[]): boolean {
  const text = search.trim().toLowerCase();
  return !text || fields.some((f) => f?.toLowerCase().includes(text));
}
