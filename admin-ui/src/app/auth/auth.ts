import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, finalize, firstValueFrom, shareReplay, tap } from 'rxjs';

export const API = 'http://localhost:5080/api';

export interface Tokens {
  accessToken: string;
  expiresAt: string;
  refreshToken: string;
}

@Injectable({ providedIn: 'root' })
export class Auth {
  private http = inject(HttpClient);
  private refreshing?: Observable<Tokens>;

  readonly tokens = signal<Tokens | null>(JSON.parse(sessionStorage.getItem('tokens') ?? 'null'));

  // The JWT payload: sub, email, role (read only, the API checks the signature)
  readonly claims = computed(() => {
    const token = this.tokens()?.accessToken;
    if (!token) return null;
    const payload = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
    return JSON.parse(atob(payload));
  });

  readonly isAdmin = computed(() => this.claims()?.role === 'Admin');

  login(email: string, password: string) {
    return this.http
      .post<Tokens>(`${API}/auth/login`, { email, password })
      .pipe(tap((tokens) => this.save(tokens)));
  }

  // One refresh at a time: every request that got a 401 waits for the same call
  refresh() {
    this.refreshing ??= this.http
      .post<Tokens>(`${API}/auth/refresh`, { refreshToken: this.tokens()?.refreshToken })
      .pipe(
        tap((tokens) => this.save(tokens)),
        finalize(() => (this.refreshing = undefined)),
        shareReplay(1),
      );
    return this.refreshing;
  }

  // For connections that cannot use the interceptor (SignalR): a token that is still valid
  async validToken() {
    const tokens = this.tokens();
    const secondsLeft = (new Date(tokens?.expiresAt ?? 0).getTime() - Date.now()) / 1000;
    if (tokens && secondsLeft > 30) return tokens.accessToken;
    return (await firstValueFrom(this.refresh())).accessToken;
  }

  logout() {
    this.save(null);
  }

  private save(tokens: Tokens | null) {
    this.tokens.set(tokens);
    if (tokens) sessionStorage.setItem('tokens', JSON.stringify(tokens));
    else sessionStorage.removeItem('tokens');
  }
}
