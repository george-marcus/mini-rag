import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { apiUrl } from '../models/api';
import { AdminProjectListResponse, CreateProjectResponse, UserListResponse } from '../models/models';

@Injectable({ providedIn: 'root' })
export class AdminService {
  private http = inject(HttpClient);

  permissions(): Observable<{ permissions: string[] }> {
    return this.http.get<{ permissions: string[] }>(apiUrl('admin/permissions'));
  }

  roles(): Observable<{ roles: string[] }> {
    return this.http.get<{ roles: string[] }>(apiUrl('admin/roles'));
  }

  users(): Observable<UserListResponse> {
    return this.http.get<UserListResponse>(apiUrl('admin/users'));
  }

  createRole(role: string): Observable<unknown> {
    return this.http.post(apiUrl('admin/roles'), { role });
  }

  rolePermissions(role: string): Observable<{ role: string; permissions: string[] }> {
    return this.http.get<{ role: string; permissions: string[] }>(apiUrl(`admin/roles/${encodeURIComponent(role)}/permissions`));
  }

  addRolePermission(role: string, permission: string): Observable<unknown> {
    return this.http.post(apiUrl(`admin/roles/${encodeURIComponent(role)}/permissions`), { role, permission });
  }

  removeRolePermission(role: string, permission: string): Observable<unknown> {
    return this.http.delete(apiUrl(`admin/roles/${encodeURIComponent(role)}/permissions`), {
      params: new HttpParams().set('permission', permission),
    });
  }

  assignUserRole(userId: string, role: string): Observable<unknown> {
    return this.http.post(apiUrl(`admin/users/${encodeURIComponent(userId)}/roles`), { userId, role });
  }

  unassignUserRole(userId: string, role: string): Observable<unknown> {
    return this.http.delete(apiUrl(`admin/users/${encodeURIComponent(userId)}/roles/${encodeURIComponent(role)}`));
  }

  listProjects(page = 1, pageSize = 100): Observable<AdminProjectListResponse> {
    const params = new HttpParams().set('page', String(page)).set('pageSize', String(pageSize));
    return this.http.get<AdminProjectListResponse>(apiUrl('admin/projects'), { params });
  }

  createProject(requiredPermission: string | null): Observable<CreateProjectResponse> {
    return this.http.post<CreateProjectResponse>(apiUrl('admin/projects'), { requiredPermission });
  }

  setProjectPermission(projectUuid: string, permission: string | null): Observable<unknown> {
    return this.http.put(apiUrl(`admin/projects/${projectUuid}/permission`), { permission });
  }

  setAssetPermission(assetId: number, permission: string | null): Observable<unknown> {
    return this.http.put(apiUrl(`admin/assets/${assetId}/permission`), { assetId, permission });
  }
}
