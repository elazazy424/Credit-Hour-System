import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, finalize, map, shareReplay, tap } from 'rxjs';
import { API } from './api.service';
import { TokenResponse, UserInfo } from './models';

const STORAGE_KEY = 'chs.admin.session';
export const STAFF_ROLES = ['Admin', 'Registrar'];

interface Session {
  accessToken: string;
  refreshToken: string;
  user: UserInfo;
}

/**
 * Signs staff in and keeps the tokens. The access token lasts 15 minutes; the interceptor swaps the
 * refresh token for new tokens when a request comes back 401. Refresh tokens work once each.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly session = signal<Session | null>(readSession());
  private refreshing$: Observable<string> | null = null;

  readonly user = computed(() => this.session()?.user ?? null);
  readonly isSignedIn = computed(() => this.session() !== null);
  readonly isStaff = computed(() => (this.user()?.roles ?? []).some((r) => STAFF_ROLES.includes(r)));
  readonly isAdmin = computed(() => (this.user()?.roles ?? []).includes('Admin'));

  accessToken(): string | null {
    return this.session()?.accessToken ?? null;
  }

  login(userName: string, password: string): Observable<UserInfo> {
    return this.http.post<TokenResponse>(`${API}/auth/login`, { userName, password }).pipe(
      tap((response) => this.store(response)),
      map((response) => response.user),
    );
  }

  /** Swaps the refresh token for new tokens. Concurrent callers share one request. */
  refresh(): Observable<string> {
    const current = this.session();
    if (!current) throw new Error('Not signed in.');
    this.refreshing$ ??= this.http
      .post<TokenResponse>(`${API}/auth/refresh`, { refreshToken: current.refreshToken })
      .pipe(
        tap((response) => this.store(response)),
        map((response) => response.accessToken),
        finalize(() => (this.refreshing$ = null)),
        shareReplay(1),
      );
    return this.refreshing$;
  }

  /** Ends this session on the server (best effort) and locally, then shows the sign-in page. */
  logout(): void {
    const current = this.session();
    if (current) {
      this.http.post(`${API}/auth/logout`, { refreshToken: current.refreshToken }).subscribe({ error: () => undefined });
    }
    this.clear();
  }

  /** Forgets the session without calling the server (for example after a failed refresh). */
  clear(returnUrl?: string): void {
    this.session.set(null);
    localStorage.removeItem(STORAGE_KEY);
    void this.router.navigate(['/login'], returnUrl ? { queryParams: { returnUrl } } : {});
  }

  private store(response: TokenResponse): void {
    const session: Session = { accessToken: response.accessToken, refreshToken: response.refreshToken, user: response.user };
    this.session.set(session);
    localStorage.setItem(STORAGE_KEY, JSON.stringify(session));
  }
}

function readSession(): Session | null {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    return raw ? (JSON.parse(raw) as Session) : null;
  } catch {
    return null;
  }
}
