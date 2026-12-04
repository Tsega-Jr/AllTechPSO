import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';

import { ApiService } from '../../../core/services/api.service';

@Component({
  selector: 'app-reset-password',
  imports: [FormsModule, RouterLink],
  templateUrl: './reset-password.html',
  styleUrl: './reset-password.scss'
})
export class ResetPassword {
  private readonly api = inject(ApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly phone = this.route.snapshot.queryParamMap.get('phone') ?? '';
  protected readonly token = this.route.snapshot.queryParamMap.get('token') ?? '';
  protected password = '';
  protected busy = false;
  protected done = false;
  protected error: string | null = null;

  get invalidLink(): boolean {
    return !this.phone.trim() || !this.token.trim();
  }

  onSubmit(): void {
    if (this.busy || this.invalidLink) {
      return;
    }

    this.busy = true;
    this.error = null;

    this.api.post<{ message: string }>('auth/reset-password', {
      phone: this.phone,
      token: this.token,
      newPassword: this.password
    }).subscribe({
      next: () => {
        this.busy = false;
        this.done = true;
        setTimeout(() => {
          void this.router.navigate(['/auth/login'], { queryParams: { reset: '1' } });
        }, 1200);
      },
      error: (err) => {
        this.busy = false;
        this.error = ApiService.errorMessage(err);
      }
    });
  }
}