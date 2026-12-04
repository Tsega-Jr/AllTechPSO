import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { ApiService } from '../../../core/services/api.service';

@Component({
  selector: 'app-forgot-password',
  imports: [FormsModule, RouterLink],
  templateUrl: './forgot-password.html',
  styleUrl: './forgot-password.scss'
})
export class ForgotPassword {
  private readonly api = inject(ApiService);

  protected phone = '';
  protected busy = false;
  protected sent = false;
  protected error: string | null = null;

  onSubmit(): void {
    if (this.busy) {
      return;
    }

    this.busy = true;
    this.error = null;

    this.api.post<{ message: string }>('auth/forgot-password', { phone: this.phone.trim() }).subscribe({
      next: () => {
        this.busy = false;
        this.sent = true;
      },
      error: (err) => {
        this.busy = false;
        this.error = ApiService.errorMessage(err);
      }
    });
  }
}