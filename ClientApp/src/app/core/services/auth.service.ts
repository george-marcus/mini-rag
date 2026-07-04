import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import { apiUrl } from '../models/api';
import { UserInfo, LoginRequest, SignalResponse, RegisterRequest } from '../models/models';


@Injectable({ providedIn: 'root' })
export class AuthService {
  private http = inject(HttpClient);

  readonly user = signal<UserInfo | null>(null);
  readonly isAuthenticated = signal<boolean>(false);
  readonly isAdmin = computed(() => (this.user()?.roles ?? []).includes('Admin'));

  login(request: LoginRequest): Observable<SignalResponse> {
    return this.http.post<SignalResponse>(apiUrl('auth/login'), request).pipe(
      tap(() => this.isAuthenticated.set(true)),
    );
  }

  register(request: RegisterRequest): Observable<SignalResponse> {
    return this.http.post<SignalResponse>(apiUrl('auth/register'), request).pipe(
      tap(() => this.isAuthenticated.set(true)),
    );
  }

  refresh(): Observable<SignalResponse> {
    return this.http.post<SignalResponse>(apiUrl('auth/refresh-token'), {});
  }

  logout(): Observable<SignalResponse> {
    return this.http.post<SignalResponse>(apiUrl('auth/logout'), {}).pipe(
      tap(() => this.clear()),
    );
  }

  revoke(): Observable<SignalResponse> {
    return this.http.post<SignalResponse>(apiUrl('auth/revoke-token'), {});
  }

  me(): Observable<UserInfo> {
    return this.http.get<UserInfo>(apiUrl('auth/me')).pipe(
      tap((info) => {
        this.user.set(info);
        this.isAuthenticated.set(true);
      }),
    );
  }

  clear(): void {
    this.user.set(null);
    this.isAuthenticated.set(false);
  }
}
