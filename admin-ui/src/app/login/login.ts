import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormField, FormRoot, email, form, required } from '@angular/forms/signals';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Auth } from '../auth/auth';

@Component({
  selector: 'app-login',
  imports: [FormField, FormRoot],
  templateUrl: './login.html',
})
export class Login {
  private auth = inject(Auth);
  private router = inject(Router);

  protected readonly model = signal({ email: '', password: '' });

  protected readonly loginForm = form(
    this.model,
    (f) => {
      required(f.email, { message: 'Enter your email.' });
      email(f.email, { message: 'That is not an email address.' });
      required(f.password, { message: 'Enter your password.' });
    },
    { submission: { action: () => this.signIn() } },
  );

  private async signIn() {
    const user = this.model();
    try {
      await firstValueFrom(this.auth.login(user.email, user.password));
    } catch (e) {
      const error = e as HttpErrorResponse;
      const message =
        error.status === 401 ? 'Wrong email or password.' : `Sign-in failed (status ${error.status}).`;
      return { kind: 'server', message };
    }

    if (!this.auth.isAdmin()) {
      this.auth.logout();
      return { kind: 'server', message: `${user.email} is not an Admin.` };
    }

    await this.router.navigate(['/approvals']);
    return undefined;
  }
}
