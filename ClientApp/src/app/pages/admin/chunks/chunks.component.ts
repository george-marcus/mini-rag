import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { ChunkSummary, ProjectSummary } from '../../../core/models/models';
import { DataService } from '../../../core/services/data.service';

@Component({
  selector: 'app-admin-chunks',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './chunks.component.html',
  styleUrl: './chunks.component.css',
})
export class AdminChunksComponent implements OnInit {
  private data = inject(DataService);

  projects = signal<ProjectSummary[]>([]);
  chunks = signal<ChunkSummary[]>([]);
  total = signal(0);
  page = signal(1);
  totalPages = signal(0);

  projectUuid: string | null = null;
  pageSize = 50;

  busy = signal(false);
  ok = signal(true);
  message = signal<string | null>(null);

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
          this.clear();
        }
      },
      error: (err: any) => this.fail(err),
    });
  }

  onProjectChange(): void {
    this.page.set(1);
    this.reload();
  }

  reload(): void {
    const id = this.projectUuid;
    if (id === null) {
      return;
    }
    this.busy.set(true);
    this.message.set(null);
    this.data.listChunks(id, this.page(), this.pageSize).subscribe({
      next: (r) => {
        this.busy.set(false);
        this.chunks.set(r.chunks);
        this.total.set(r.total);
        this.totalPages.set(r.total_pages);
      },
      error: (err: any) => {
        this.busy.set(false);
        this.fail(err);
      },
    });
  }

  prev(): void {
    if (this.page() > 1) {
      this.page.update((p) => p - 1);
      this.reload();
    }
  }

  next(): void {
    if (this.page() < this.totalPages()) {
      this.page.update((p) => p + 1);
      this.reload();
    }
  }

  reset(): void {
    const id = this.projectUuid;
    if (id === null || !confirm('Delete all chunks and the vector collection for this project?')) {
      return;
    }
    this.run(this.data.resetChunks(id), () => {
      this.page.set(1);
      this.reload();
    });
  }

  pageOf(c: ChunkSummary): number | null {
    if (!c.metadata) {
      return null;
    }
    try {
      const meta = JSON.parse(c.metadata);
      return typeof meta?.page === 'number' ? meta.page : null;
    } catch {
      return null;
    }
  }

  private clear(): void {
    this.chunks.set([]);
    this.total.set(0);
    this.totalPages.set(0);
    this.page.set(1);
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
