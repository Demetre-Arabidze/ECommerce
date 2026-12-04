import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { ContentState } from '../../shared/ui/content-state/content-state';
import { PageHeading } from '../../shared/ui/page-heading/page-heading';
import { AccountProfile } from './account-profile';

@Component({
  selector: 'app-account-overview',
  imports: [ContentState, PageHeading, RouterLink],
  templateUrl: './account-overview.html',
  styleUrl: './account-overview.scss',
})
export class AccountOverview {
  protected readonly auth = inject(AuthService);
  protected readonly profile = inject(AccountProfile).resource;
}
