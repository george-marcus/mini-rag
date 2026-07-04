import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { AssetSummary, ProcessRequest, ProjectSummary } from '../../../core/models/models';
import { DataService } from '../../../core/services/data.service';

@Component({
  selector: 'app-admin-processing',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './processing.component.html',
  styleUrl: './processing.component.css',
})
export class AdminProcessingComponent implements OnInit {
  private data = inject(DataService);

  projects = signal<ProjectSummary[]>([]);
  assets = signal<AssetSummary[]>([]);

  projectUuid: string | null = null;
  selectedAsset: AssetSummary | null = null;

  chunkSize = 512;
  overlapSize = 50;
  doReset = 0;

  busy = signal(false);
  ok = signal(true);
  message = signal<string | null>(null);
  result = signal<string | null>(null);

  ngOnInit(): void {
    this.loadProjects();
  }

  loadProjects(): void {
    this.data.listProjects().subscribe({
      next: (r) => {
        this.projects.set(r.projects);
        const current = this.projectUuid;
        if (current !== null && !r.projects.some((p) => p.project_uuid === current)) {
          this.projectUuid = null;
          this.clearAssets();
        }
      },
      error: (err: any) => this.fail(err),
    });
  }

  onProjectChange(): void {
    this.clearAssets();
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

  private clearAssets(): void {
    this.assets.set([]);
    this.selectedAsset = null;
  }

  process(): void {
    const id = this.projectUuid;
    if (id !== null) {
      this.run(this.data.process(id, this.request()));
    }
  }

  processAndPush(): void {
    const id = this.projectUuid;
    if (id !== null) {
      this.run(this.data.processAndPush(id, this.request()));
    }
  }

  private request(): ProcessRequest {
    return {
      fileId: this.selectedAsset?.asset_name ?? null,
      chunkSize: this.chunkSize,
      overlapSize: this.overlapSize,
      doReset: this.doReset,
    };
  }

  private run(obs: Observable<unknown>): void {
    this.busy.set(true);
    this.message.set(null);
    obs.subscribe({
      next: (v: unknown) => {
        this.busy.set(false);
        this.ok.set(true);
        this.message.set('Success');
        this.result.set(JSON.stringify(v, null, 2));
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
    this.result.set(err?.error ? JSON.stringify(err.error, null, 2) : null);
  }
}
