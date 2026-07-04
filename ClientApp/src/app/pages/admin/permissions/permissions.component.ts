import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { AdminService } from '../../../core/services/admin.service';
import { UserSummary } from '../../../core/models/models';

@Component({
  selector: 'app-admin-permissions',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './permissions.component.html',
  styleUrl: './permissions.component.css',
})
export class AdminPermissionsComponent implements OnInit {
  private admin = inject(AdminService);

  roles = signal<string[]>([]);
  permissions = signal<string[]>([]);
  users = signal<UserSummary[]>([]);
  rolePerms = signal<string[]>([]);

  newRole = '';
  selectedRole: string | null = null;
  newPermission: string | null = null;
  selectedUserId: string | null = null;
  newUserRole: string | null = null;

  busy = signal(false);
  ok = signal(true);
  message = signal<string | null>(null);

  ngOnInit(): void {
    this.loadAll();
  }

  loadAll(): void {
    this.admin.roles().subscribe({ next: (v) => this.roles.set(v.roles ?? []), error: () => this.roles.set([]) });
    this.admin.permissions().subscribe({ next: (v) => this.permissions.set(v.permissions ?? []), error: () => this.permissions.set([]) });
    this.reloadUsers();
  }

  onRoleChange(): void {
    this.newPermission = null;
    this.loadRolePermissions();
  }

  private loadRolePermissions(): void {
    const role = this.selectedRole;
    if (role === null) {
      this.rolePerms.set([]);
      return;
    }
    this.admin.rolePermissions(role).subscribe({
      next: (v) => this.rolePerms.set(v.permissions ?? []),
      error: () => this.rolePerms.set([]),
    });
  }

  currentUser(): UserSummary | undefined {
    return this.users().find((u) => u.user_id === this.selectedUserId);
  }

  assignablePermissions(): string[] {
    const assigned = new Set(this.rolePerms());
    return this.permissions().filter((p) => !assigned.has(p));
  }

  assignableRoles(user: UserSummary): string[] {
    const held = new Set(user.roles);
    return this.roles().filter((r) => !held.has(r));
  }

  createRole(): void {
    const name = this.newRole.trim();
    if (!name) {
      return;
    }
    this.run(this.admin.createRole(name), () => {
      this.newRole = '';
      this.admin.roles().subscribe({ next: (v) => this.roles.set(v.roles ?? []) });
    });
  }

  addPermission(): void {
    const role = this.selectedRole;
    const permission = this.newPermission;
    if (role === null || permission === null) {
      return;
    }
    this.run(this.admin.addRolePermission(role, permission), () => {
      this.newPermission = null;
      this.loadRolePermissions();
    });
  }

  removePermission(permission: string): void {
    const role = this.selectedRole;
    if (role === null) {
      return;
    }
    this.run(this.admin.removeRolePermission(role, permission), () => this.loadRolePermissions());
  }

  assignRole(): void {
    const userId = this.selectedUserId;
    const role = this.newUserRole;
    if (userId === null || role === null) {
      return;
    }
    this.run(this.admin.assignUserRole(userId, role), () => {
      this.newUserRole = null;
      this.reloadUsers();
    });
  }

  unassignRole(role: string): void {
    const userId = this.selectedUserId;
    if (userId === null) {
      return;
    }
    this.run(this.admin.unassignUserRole(userId, role), () => this.reloadUsers());
  }

  private reloadUsers(): void {
    this.admin.users().subscribe({ next: (v) => this.users.set(v.users ?? []), error: () => this.users.set([]) });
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
        this.ok.set(false);
        this.message.set(err?.error?.signal ?? err?.error?.error ?? err?.message ?? 'Request failed');
      },
    });
  }
}
