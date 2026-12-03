import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

const tokens = (access: string, refresh: string) => ({
  accessToken: access, accessTokenExpiresAt: '', refreshToken: refresh, refreshTokenExpiresAt: '',
  user: { id: 'u1', userName: 'lecturer', displayName: null, email: null, roles: ['Instructor'], studentId: null, instructorId: 1 },
});

describe('authInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let auth: AuthService;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter([{ path: '**', children: [] }]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);

    auth.login('lecturer', 'x').subscribe();
    backend.expectOne('/api/v1/auth/login').flush(tokens('old-access', 'old-refresh'));
  });

  afterEach(() => backend.verify());

  it('sends the access token', () => {
    http.get('/api/v1/semesters').subscribe();
    expect(backend.expectOne('/api/v1/semesters').request.headers.get('Authorization')).toBe('Bearer old-access');
  });

  it('refreshes once on 401 and retries with the new token', () => {
    let result: unknown;
    http.get('/api/v1/semesters').subscribe((r) => (result = r));

    backend.expectOne('/api/v1/semesters').flush(null, { status: 401, statusText: 'Unauthorized' });
    const refresh = backend.expectOne('/api/v1/auth/refresh');
    expect(refresh.request.body).toEqual({ refreshToken: 'old-refresh' });
    refresh.flush(tokens('new-access', 'new-refresh'));

    const retry = backend.expectOne('/api/v1/semesters');
    expect(retry.request.headers.get('Authorization')).toBe('Bearer new-access');
    retry.flush({ ok: true });
    expect(result).toEqual({ ok: true });
  });

  it('shares one refresh between parallel requests', () => {
    http.get('/api/v1/a').subscribe();
    http.get('/api/v1/b').subscribe();
    backend.expectOne('/api/v1/a').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/v1/b').flush(null, { status: 401, statusText: 'Unauthorized' });

    backend.expectOne('/api/v1/auth/refresh').flush(tokens('new-access', 'new-refresh'));
    backend.expectOne('/api/v1/a').flush({});
    backend.expectOne('/api/v1/b').flush({});
  });

  it('signs out when the refresh fails', () => {
    let failed = false;
    http.get('/api/v1/semesters').subscribe({ error: () => (failed = true) });
    backend.expectOne('/api/v1/semesters').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/v1/auth/refresh').flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(failed).toBe(true);
    expect(auth.isSignedIn()).toBe(false);
    expect(localStorage.getItem('chs.instructor.session')).toBeNull();
  });
});
