import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpErrorResponse, httpResource } from '@angular/common/http';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { HubConnectionBuilder } from '@microsoft/signalr';
import { firstValueFrom } from 'rxjs';
import { API, Auth } from '../auth/auth';

const HUB = 'http://localhost:5080/hubs/change-requests';

interface ChangeRequest {
  id: number;
  productId: number;
  oldPrice: number;
  newPrice: number;
  reason: string;
  proposedBy: string;
}

interface Product {
  id: number;
  name: string;
}

@Component({
  selector: 'app-approvals',
  imports: [DatePipe, DecimalPipe],
  templateUrl: './approvals.html',
})
export class Approvals {
  private http = inject(HttpClient);
  private router = inject(Router);
  protected auth = inject(Auth);

  protected readonly requests = httpResource<ChangeRequest[]>(
    () => `${API}/change-requests?status=Pending`,
  );
  protected readonly products = httpResource<Product[]>(() => `${API}/products`);
  protected readonly message = signal('');
  protected readonly alert = signal<ChangeRequest | null>(null);
  protected readonly live = signal(false);

  // One SignalR connection for this page: the API pushes change requests to it
  private hub = new HubConnectionBuilder()
    .withUrl(HUB, {
      accessTokenFactory: () => this.auth.validToken(),
      withCredentials: false, // we send a token, not cookies
    })
    .withAutomaticReconnect()
    .build();

  constructor() {
    this.hub.on('RequestFiled', (request: ChangeRequest) => {
      this.alert.set(request);
      this.requests.reload();
    });
    this.hub.on('RequestReviewed', () => this.requests.reload());

    this.hub.onreconnecting(() => this.live.set(false));
    this.hub.onreconnected(() => {
      this.live.set(true);
      this.requests.reload(); // something may have happened while we were offline
    });
    this.hub.onclose(() => this.live.set(false));

    this.hub.start().then(() => this.live.set(true));
    inject(DestroyRef).onDestroy(() => this.hub.stop());
  }

  protected productName(id: number) {
    return this.products.value()?.find((p) => p.id === id)?.name ?? `Product ${id}`;
  }

  protected async review(request: ChangeRequest, action: 'approve' | 'reject') {
    try {
      await firstValueFrom(this.http.post(`${API}/change-requests/${request.id}/${action}`, {}));
      this.message.set(`Request ${request.id}: ${action === 'approve' ? 'approved' : 'rejected'}.`);
    } catch (e) {
      const error = e as HttpErrorResponse;
      this.message.set(`Request ${request.id}: ${error.status} ${error.error?.detail ?? ''}`);
    }
    this.requests.reload();
  }

  protected logout() {
    this.auth.logout();
    this.router.navigate(['/login']);
  }
}
