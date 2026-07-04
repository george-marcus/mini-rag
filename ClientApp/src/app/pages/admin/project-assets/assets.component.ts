import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { AssetSummary, ProjectSummary } from '../../../core/models/models';
import { AdminService } from '../../../core/services/admin.service';
import { DataService } from '../../../core/services/data.service';
import { TusUploadService } from '../../../core/services/tus-upload.service';

@Component({
  selector: 'app-admin-assets',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './assets.component.html',
  styleUrl: './assets.component.css',
})
export class AdminAssetsComponent implements OnInit {
  private admin = inject(AdminService);
  private data = inject(DataService);
  tus = inject(TusUploadService);

  projects = signal<ProjectSummary[]>([]);
  assets = signal<AssetSummary[]>([]);
  permissions = signal<string[]>([]);

  projectUuid: string | null = null;
  uploadPermission = '';
  file: File | null = null;

  busy = signal(false);
  ok = signal(true);
  message = signal<string | null>(null);

  ngOnInit(): void {
    this.loadProjects();
    this.admin.permissions().subscribe({
      next: (r) => this.permissions.set(r.permissions),
      error: () => this.permissions.set([]),
    });
  }

  loadProjects(): void {
    this.data.listProjects().subscribe({
      next: (r) => {
        this.projects.set(r.projects);
        const current = this.projectUuid;
        if (current !== null && !r.projects.some((p) => p.project_uuid === current)) {
          this.projectUuid = null;
          this.assets.set([]);
        }
      },
      error: (err: any) => this.fail(err),
    });
  }

  onProjectChange(): void {
    this.assets.set([]);
    this.loadAssets();
  }

  private loadAssets(): void {
    const id = this.projectUuid;
    if (id === null) {
      return;
    }
    this.data.listAssets(id).subscribe({
      next: (r) => this.assets.set(r.assets),
      error: () => this.assets.set([]),
    });
  }

  onFile(event: Event): void {
    this.file = (event.target as HTMLInputElement).files?.[0] ?? null;
  }

  upload(): void {
    const id = this.projectUuid;
    if (this.file && id !== null) {
      this.run(this.data.upload(id, this.file, this.uploadPermission || undefined), () => this.loadAssets());
    }
  }

  uploadResumable(): void {
    const id = this.projectUuid;
    if (!this.file || id === null) {
      return;
    }
    this.message.set(null);
    this.tus.startUpload(
      id,
      this.file,
      () => {
        this.ok.set(true);
        this.message.set('Resumable upload complete');
        this.loadAssets();
      },
      (err: Error) => {
        this.ok.set(false);
        this.message.set(err.message || 'Upload failed');
      },
    );
  }

  deleteAsset(asset: AssetSummary): void {
    const id = this.projectUuid;
    if (id !== null) {
      this.run(this.data.deleteAsset(id, asset.asset_id), () => this.loadAssets());
    }
  }

  setPermission(asset: AssetSummary, permission: string): void {
    this.run(this.admin.setAssetPermission(asset.asset_id, permission || null), () => this.loadAssets());
  }

  private run(obs: Observable<unknown>, onDone?: () => void): void {
    this.busy.set(true);
    this.message.set(null);
    obs.subscribe({
      next: () => {
        this.busy.set(false);
        this.ok.set(true);
        this.message.set('Success');
        onDone?.();
      },
      error: (err: any) => {
        this.busy.set(false);
        this.fail(err);
      },
    });
  }

  private fail(err: any): void {
    this.ok.set(false);
    this.message.set(err?.error?.signal ?? err?.message ?? 'Request failed');
  }
}
