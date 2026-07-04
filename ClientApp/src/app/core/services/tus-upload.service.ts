import { Injectable, signal } from '@angular/core';
import * as tus from 'tus-js-client';
import { apiUrl, readCookie } from '../models/api';

const CSRF_COOKIE = 'XSRF-TOKEN';
const CSRF_HEADER = 'X-CSRF-TOKEN';

export interface UploadProgress {
  bytesUploaded: number;
  bytesTotal: number;
  percentage: number;
}

export type UploadState = 'idle' | 'uploading' | 'paused' | 'complete' | 'error';

@Injectable({ providedIn: 'root' })
export class TusUploadService {
  private upload: tus.Upload | null = null;

  progress = signal<UploadProgress | null>(null);
  state = signal<UploadState>('idle');
  errorMessage = signal<string>('');

  startUpload(
    projectUuid: string,
    file: File,
    onSuccess: () => void,
    onError: (error: Error) => void,
    requiredPermission?: string,
  ): void {
    this.state.set('uploading');
    this.progress.set(null);
    this.errorMessage.set('');

    const metadata: Record<string, string> = {
      filename: file.name,
      filetype: file.type,
      projectUuid,
    };
    if (requiredPermission) {
      metadata['requiredPermission'] = requiredPermission;
    }

    this.upload = new tus.Upload(file, {
      endpoint: apiUrl('data/tus'),
      retryDelays: [0, 1000, 3000, 5000, 10000],
      chunkSize: 5 * 1024 * 1024,
      metadata,
      onBeforeRequest: (req) => {
        const xhr = req.getUnderlyingObject() as XMLHttpRequest;
        xhr.withCredentials = true;
        const token = readCookie(CSRF_COOKIE);
        if (token) {
          req.setHeader(CSRF_HEADER, token);
        }
      },
      onError: (error: Error) => {
        this.state.set('error');
        this.errorMessage.set(error.message);
        onError(error);
      },
      onProgress: (bytesUploaded: number, bytesTotal: number) => {
        this.progress.set({
          bytesUploaded,
          bytesTotal,
          percentage: Math.round((bytesUploaded / bytesTotal) * 100),
        });
      },
      onSuccess: () => {
        this.state.set('complete');
        onSuccess();
      },
    });

    this.upload.findPreviousUploads().then((previousUploads) => {
      if (previousUploads.length > 0) {
        this.upload!.resumeFromPreviousUpload(previousUploads[0]);
      }
      this.upload!.start();
    });
  }

  pauseUpload(): void {
    if (this.upload) {
      this.upload.abort();
      this.state.set('paused');
    }
  }

  resumeUpload(): void {
    if (this.upload) {
      this.state.set('uploading');
      this.upload.start();
    }
  }

  cancelUpload(): void {
    if (this.upload) {
      this.upload.abort(true);
      this.upload = null;
      this.state.set('idle');
      this.progress.set(null);
    }
  }

  reset(): void {
    this.upload = null;
    this.state.set('idle');
    this.progress.set(null);
    this.errorMessage.set('');
  }
}
