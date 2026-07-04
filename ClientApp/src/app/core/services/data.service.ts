import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { apiUrl } from '../models/api';
import { ProjectListResponse, AssetListResponse, ChunkListResponse, SignalResponse, ProcessRequest, PushRequest } from '../models/models';

@Injectable({ providedIn: 'root' })
export class DataService {
  private http = inject(HttpClient);

  listProjects(page = 1, pageSize = 100): Observable<ProjectListResponse> {
    const params = { page: String(page), pageSize: String(pageSize) };
    return this.http.get<ProjectListResponse>(apiUrl('data/projects'), { params });
  }

  listAssets(projectUuid: string): Observable<AssetListResponse> {
    return this.http.get<AssetListResponse>(apiUrl(`data/projects/${projectUuid}/assets`));
  }

  listChunks(projectUuid: string, page = 1, pageSize = 50): Observable<ChunkListResponse> {
    const params = { page: String(page), pageSize: String(pageSize) };
    return this.http.get<ChunkListResponse>(apiUrl(`data/projects/${projectUuid}/chunks`), { params });
  }

  resetChunks(projectUuid: string): Observable<SignalResponse> {
    return this.http.delete<SignalResponse>(apiUrl(`data/chunks/${projectUuid}`));
  }

  upload(projectUuid: string, file: File, requiredPermission?: string): Observable<SignalResponse> {
    const form = new FormData();
    form.append('File', file);
    if (requiredPermission) {
      form.append('RequiredPermission', requiredPermission);
    }
    return this.http.post<SignalResponse>(apiUrl(`data/upload/${projectUuid}`), form);
  }

  process(projectUuid: string, request: ProcessRequest): Observable<SignalResponse> {
    return this.http.post<SignalResponse>(apiUrl(`data/process/${projectUuid}`), request);
  }

  processAndPush(projectUuid: string, request: ProcessRequest): Observable<SignalResponse> {
    return this.http.post<SignalResponse>(apiUrl(`data/process-and-push/${projectUuid}`), request);
  }

  push(projectUuid: string, request: PushRequest): Observable<SignalResponse> {
    return this.http.post<SignalResponse>(apiUrl(`data/index/push/${projectUuid}`), request);
  }

  info(projectUuid: string): Observable<SignalResponse> {
    return this.http.get<SignalResponse>(apiUrl(`data/index/info/${projectUuid}`));
  }

  deleteProject(projectUuid: string): Observable<SignalResponse> {
    return this.http.delete<SignalResponse>(apiUrl(`data/project/${projectUuid}`));
  }

  deleteAsset(projectUuid: string, assetId: number): Observable<SignalResponse> {
    return this.http.delete<SignalResponse>(apiUrl(`data/asset/${projectUuid}/${assetId}`));
  }
}
