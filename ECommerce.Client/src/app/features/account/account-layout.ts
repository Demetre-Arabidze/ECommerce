import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import {
  LucideHeart,
  LucideLayoutDashboard,
  LucideLogOut,
  LucideMapPin,
  LucidePackage,
  LucideShield,
  LucideUserRound,
} from '@lucide/angular';
import { AuthService } from '../../core/auth/auth.service';
import { AccountProfile } from './account-profile';

@Component({
  selector: 'app-account-layout',
  imports: [
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
    LucideHeart,
    LucideLayoutDashboard,
    LucideLogOut,
    LucideMapPin,
    LucidePackage,
    LucideShield,
    LucideUserRound,
  ],
  providers: [AccountProfile],
  templateUrl: './account-layout.html',
  styleUrl: './account-layout.scss',
})
export class AccountLayout {
  protected readonly auth = inject(AuthService);
}
