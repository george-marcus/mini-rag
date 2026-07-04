import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { AdminProjectSummary } from '../../../core/models/models';
import { AdminService } from '../../../core/services/admin.service';
import { DataService } from '../../../core/services/data.service';

@Component({
  selector: 'app-admin-projects',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './projects.component.html',
  styleUrl: './projects.component.css',
})
export class AdminProjectsComponent implements OnInit {
  private admin = inject(AdminService);
  private data = inject(DataService);

  projects = signal<AdminProjectSummary[]>([]);
  permissions = signal<string[]>([]);
  newPermission = '';

  busy = signal(false);
  ok = signal(true);
  message = signal<string | null>(null);

  ngOnInit(): void {
    this.load();
    this.admin.permissions().subscribe({
      next: (r) => this.permissions.set(r.permissions),
      error: () => this.permissions.set([]),
    });
  }

  load(): void {
    this.admin.listProjects().subscribe({
      next: (r) => this.projects.set(r.projects),
      error: (err) => this.fail(err),
    });
  }

  create(): void {
    this.run(this.admin.createProject(this.newPermission || null), () => {
      this.newPermission = '';
      this.load();
    });
  }

  remove(p: AdminProjectSummary): void {
    this.run(this.data.deleteProject(p.project_uuid), () => this.load());
  }

  setPermission(p: AdminProjectSummary, permission: string): void {
    this.run(this.admin.setProjectPermission(p.project_uuid, permission || null), () => this.load());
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
      error: (err) => {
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
