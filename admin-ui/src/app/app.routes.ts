import { Routes } from '@angular/router';
import { adminGuard } from './auth/admin-guard';
import { Approvals } from './approvals/approvals';
import { Login } from './login/login';

export const routes: Routes = [
  { path: 'login', component: Login },
  { path: 'approvals', component: Approvals, canActivate: [adminGuard] },
  { path: '', redirectTo: 'approvals', pathMatch: 'full' },
];
