import { Routes } from '@angular/router';
import { authGuard } from '../guards/auth.guard';
import { adminGuard } from '../guards/admin.guard';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  {
    path: 'login',
    loadComponent: () => import('../../pages/login/login.component').then((m) => m.LoginComponent),
  },
  {
    path: 'register',
    loadComponent: () => import('../../pages/register/register.component').then((m) => m.RegisterComponent),
  },
  {
    path: 'dashboard',
    canActivate: [authGuard],
    loadComponent: () => import('../../pages/dashboard/dashboard.component').then((m) => m.DashboardComponent),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'search' },
      { path: 'search', loadComponent: () => import('../../pages/search/search.component').then((m) => m.SearchComponent) },
      { path: 'admin', canActivate: [adminGuard], loadComponent: () => import('../../pages/admin/admin.component').then((m) => m.AdminComponent) },
      {
        path: 'admin/projects',
        canActivate: [adminGuard],
        loadComponent: () => import('../../pages/admin/projects/projects.component').then((m) => m.AdminProjectsComponent),
      },
      {
        path: 'admin/assets',
        canActivate: [adminGuard],
        loadComponent: () => import('../../pages/admin/project-assets/assets.component').then((m) => m.AdminAssetsComponent),
      },
      {
        path: 'admin/chunks',
        canActivate: [adminGuard],
        loadComponent: () => import('../../pages/admin/chunks/chunks.component').then((m) => m.AdminChunksComponent),
      },
      {
        path: 'admin/processing',
        canActivate: [adminGuard],
        loadComponent: () => import('../../pages/admin/processing/processing.component').then((m) => m.AdminProcessingComponent),
      },
      {
        path: 'admin/permissions',
        canActivate: [adminGuard],
        loadComponent: () => import('../../pages/admin/permissions/permissions.component').then((m) => m.AdminPermissionsComponent),
      },
    ],
  },
  { path: '**', redirectTo: 'dashboard' },
];
