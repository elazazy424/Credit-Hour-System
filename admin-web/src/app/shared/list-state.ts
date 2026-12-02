import { DestroyRef, Signal, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { Observable, Subject, catchError, debounceTime, map, merge, of, switchMap, tap } from 'rxjs';
import { PagedResult } from '../core/models';

/**
 * Loads a paged list whenever its filter changes (debounced for typing) or reload() is called.
 * Must be created in an injection context (a component field or constructor).
 */
export class ListState<TFilter, TItem> {
  readonly items = signal<TItem[]>([]);
  readonly total = signal(0);
  /** Starts true so "no results" doesn't flash before the first load. */
  readonly loading = signal(true);
  readonly failed = signal<unknown>(null);
  private readonly reload$ = new Subject<void>();
  private current: TFilter | null = null;

  constructor(filter: Signal<TFilter>, load: (filter: TFilter) => Observable<PagedResult<TItem>>) {
    merge(toObservable(filter).pipe(debounceTime(250)), this.reload$.pipe(map(() => this.current as TFilter)))
      .pipe(
        tap((f) => {
          this.current = f;
          this.loading.set(true);
          this.failed.set(null);
        }),
        switchMap((f) =>
          load(f).pipe(
            catchError((error: unknown) => {
              this.failed.set(error);
              return of(null);
            }),
          ),
        ),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((result) => {
        this.loading.set(false);
        if (result) {
          this.items.set(result.items);
          this.total.set(result.totalCount);
        }
      });
  }

  reload(): void {
    if (this.current !== null) this.reload$.next();
  }
}
