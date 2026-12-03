import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { environment } from '../../environments/environment';

export interface SiteContactDetails {
  email: string;
  phone: string;
  whatsAppPhone: string;
}

@Injectable({ providedIn: 'root' })
export class SiteContactService {
  readonly details = signal<SiteContactDetails | null>(null);
  private readonly http = inject(HttpClient);

  constructor() {
    this.http.get<SiteContactDetails>(`${environment.apiBaseUrl}/api/v1/site/contact`).subscribe({
      next: (details) => this.details.set(details),
      error: () => this.details.set(null)
    });
  }
}
