import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { switchMap } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';

@Component({
  selector: 'app-register',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './register.component.html',
  styleUrl: './register.component.css',
})
export class RegisterComponent {
  private auth = inject(AuthService);
  private router = inject(Router);

  username = '';
  password = '';
  loading = signal(false);
  error = signal<string | null>(null);

  submit(): void {
    if (!this.username || !this.password) {
      this.error.set('Username and password are required.');
      return;
    }
    this.loading.set(true);
    this.error.set(null);

    this.auth
      .register({ username: this.username, password: this.password })
      .pipe(switchMap(() => this.auth.me()))
      .subscribe({
        next: () => this.router.navigate(['/dashboard']),
        error: (err) => {
          this.loading.set(false);
          const errors = err?.error?.errors as { description: string }[] | undefined;
          this.error.set(errors?.length ? errors.map((e) => e.description).join(' ') : 'Registration failed.');
        },
      });
  }
}
