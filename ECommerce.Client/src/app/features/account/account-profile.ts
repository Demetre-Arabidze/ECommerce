import { Injectable, inject, linkedSignal, signal } from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';
import { sessionResource } from '../../core/auth/customer-resource';

@Injectable()
export class AccountProfile {
  private readonly auth = inject(AuthService);
  readonly resource = sessionResource(signal(true), () => this.auth.getProfile());
  readonly saving = linkedSignal({ source: this.auth.user, computation: () => false });
}
