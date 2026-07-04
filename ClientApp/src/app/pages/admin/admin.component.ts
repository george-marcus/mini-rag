import { Component } from '@angular/core';
import { AdminProjectsComponent } from './projects/projects.component';
import { AdminAssetsComponent } from './project-assets/assets.component';
import { AdminChunksComponent } from './chunks/chunks.component';
import { AdminProcessingComponent } from './processing/processing.component';
import { AdminPermissionsComponent } from './permissions/permissions.component';

@Component({
  selector: 'app-admin',
  standalone: true,
  imports: [AdminProjectsComponent, AdminAssetsComponent, AdminChunksComponent, AdminProcessingComponent, AdminPermissionsComponent],
  templateUrl: './admin.component.html',
  styleUrl: './admin.component.css',
})
export class AdminComponent {}
